namespace StrikeKings.Core
{
    internal sealed partial class CommandProcessor
    {
        // Trusted host tick. At most one engine operation per call.
        // Participant commands must never enter through this method.
        // The normal timed dispatchers remain responsible for reaction
        // timing, effect consumption, resource spending and finalization.
        internal AutomaticResolutionResult AdvanceAutomaticResolution(double nowSeconds)
        {
            if (isProcessing || IsControllerBusy() ||
                (!controller.IsDisposed &&
                 (controller.Attacks.IsDeclaringSequence ||
                  controller.Attacks.IsExecutingAttemptOperation)))
                return new AutomaticResolutionResult(AutomaticResolutionOutcome.Busy);

            if (controller.IsDisposed || !controller.IsActive)
            {
                ClearIssuedDecision();
                ObserveTurnClockAfterOperation(nowSeconds);
                return new AutomaticResolutionResult(
                    !controller.IsDisposed && controller.Status == MatchStatus.Completed
                        ? AutomaticResolutionOutcome.MatchCompleted
                        : AutomaticResolutionOutcome.MatchUnavailable);
            }

            if (!ReactionOpportunityScheduler.IsValidTimestamp(nowSeconds) ||
                !TrySampleTurnClock(nowSeconds))
                return new AutomaticResolutionResult(AutomaticResolutionOutcome.ClockRejected);

            isProcessing = true;
            try
            {
                if (!controller.ReactionScheduling.TryAdvanceAndConsume(nowSeconds))
                {
                    SynchronizeIssuedDecision();
                    return new AutomaticResolutionResult(AutomaticResolutionOutcome.ClockRejected);
                }

                SynchronizeIssuedDecision();
                var reactions = controller.Reactions;

                // The manager owns an already committed Special, including
                // any pending defeat evidence. Never bypass that ownership
                // by dispatching a generic pending-victory operation first.
                if (reactions.HasPendingSpecialCommitment)
                {
                    ClearIssuedDecision();
                    const AutomaticResolutionOperation operation =
                        AutomaticResolutionOperation.RetrySpecialSelection;

                    if (reactions.CurrentState != ReactionWindowState.Resolving ||
                        !reactions.CurrentWindowId.HasValue)
                        return Integrity(operation);

                    var result = reactions.TryCompleteSelection(reactions.CurrentWindowId.Value);
                    AutomaticResolutionOutcome outcome;

                    if (result.IsMatchCompleted || controller.Status == MatchStatus.Completed)
                        outcome = AutomaticResolutionOutcome.MatchCompleted;
                    else if (result.WasFinalized &&
                        (result.Outcome == ReactionSelectionOutcome.Resolved ||
                         result.Outcome == ReactionSelectionOutcome.FinalizedWithoutSuccessfulEffect))
                        outcome = AutomaticResolutionOutcome.Progressed;
                    else if (result.Outcome == ReactionSelectionOutcome.FinalizationPending ||
                             result.Outcome == ReactionSelectionOutcome.VictoryPending)
                        outcome = AutomaticResolutionOutcome.RetryRequired;
                    else
                        outcome = AutomaticResolutionOutcome.IntegrityRecoveryRequired;

                    return new AutomaticResolutionResult(outcome, operation,
                        reactionOutcome: result.Outcome);
                }

                // Available, readiness and claimed windows all belong to
                // participants. Clock expiry/closure above is the only
                // autonomous handling of an uncommitted decision.
                if (controller.HasPendingReactionDecision)
                    return new AutomaticResolutionResult(AutomaticResolutionOutcome.AwaitingReaction);

                if (controller.HasPendingVictory)
                {
                    ClearIssuedDecision();
                    return controller.RetryAutomaticPendingOutcome();
                }

                if (controller.IsResolving)
                {
                    ClearIssuedDecision();
                    if (controller.Match.HasCommittedNowOrNeverThisTurn)
                    {
                        const AutomaticResolutionOperation operation =
                            AutomaticResolutionOperation.RetryNowOrNeverCommitment;
                        var commitment = controller.NowOrNeverCommitments.ActiveCommitment;
                        if (!controller.NowOrNeverCommitments.OwnsCurrentCommitment(commitment))
                            return Integrity(operation);

                        switch (commitment.State)
                        {
                            case NowOrNeverExecutionState.Committed:
                            case NowOrNeverExecutionState.Failed:
                            case NowOrNeverExecutionState.AwaitingFinalization:
                            case NowOrNeverExecutionState.AwaitingResolutionRelease:
                                var result = controller.RetryCommittedNowOrNeverResolution(
                                    commitment.PlayerId, commitment);
                                return controller.ClassifyAutomaticRecovery(operation, result.Outcome);
                            default:
                                return Integrity(operation);
                        }
                    }

                    if (!controller.Match.HasCommittedOrdinaryAttackThisTurn)
                        return Integrity();

                    var session = controller.Attacks.ActiveSession;
                    if (!OwnsAutomaticAttackSession(session) || session.IsTerminal)
                        return Integrity();

                    switch (session.State)
                    {
                        case AttackChainResolutionState.Ready:
                            return ClassifyAttackOperation(
                                AutomaticResolutionOperation.BeginAttackAttempt,
                                controller.BeginAttackAttemptWithReactions(session,
                                    session.Chain.ResolvedAttemptCount, nowSeconds));

                        case AttackChainResolutionState.AwaitingContact:
                            return ClassifyAttackOperation(
                                AutomaticResolutionOperation.ResolveAttackContact,
                                controller.ResolveAttackContactWithReactions(session,
                                    session.CurrentExecution, nowSeconds));

                        case AttackChainResolutionState.AwaitingFinalization:
                            var finalization = controller.FinalizeAttackAttemptWithReactions(
                                session, session.CurrentAttackResult, nowSeconds);
                            return ClassifyAttackOperation(
                                AutomaticResolutionOperation.FinalizeAttackAttempt,
                                finalization,
                                finalization.OperationResult?.Outcome ==
                                    AttackChainFinalizationOutcome.FinalizationPending);

                        default:
                            // A leaked lock, failed cleanup or transient
                            // state outside an operation is not permission
                            // to roll back, discard or synthesize evidence.
                            return Integrity();
                    }
                }

                // Recover a committed sequence whose authoritative cleanup
                // completed but whose phase/victory dispatch did not.
                if (controller.CurrentPhase == MatchPhase.Attack &&
                    controller.Match.HasCommittedAttackThisTurn)
                {
                    ClearIssuedDecision();
                    if (controller.Match.HasCommittedNowOrNeverThisTurn)
                        return controller.ResumeAutomaticFinalizedNowOrNever();

                    var session = controller.Attacks.ActiveSession;
                    if (!OwnsAutomaticAttackSession(session) ||
                        !session.IsTerminal || session.SequenceResult == null)
                        return Integrity();

                    if (session.SequenceResult.EndedByDefeat)
                        return controller.ResumeAutomaticCleanedAttackVictory(session);

                    var completion = controller.CompleteAttackPhaseWithReactions(
                        session.Chain.AttackerId, nowSeconds);
                    return controller.ClassifyAutomaticRecovery(
                        AutomaticResolutionOperation.CompleteAttackPhase, completion.Outcome);
                }

                if (controller.Match.PlayerOne.IsDefeated ||
                    controller.Match.PlayerTwo.IsDefeated)
                    return Integrity();

                if (IsTimedOrdinaryDecisionExpired)
                    return AdvanceExpiredTurn(nowSeconds);

                return new AutomaticResolutionResult(
                    AutomaticResolutionOutcome.AwaitingParticipantDecision);
            }
            finally
            {
                // Every state-changing operation invalidated its issued
                // participant context before dispatch, including exceptions.
                try { ObserveTurnClockAfterOperation(nowSeconds); }
                finally { isProcessing = false; }
            }
        }

        private bool OwnsAutomaticAttackSession(AttackChainResolutionSession session) =>
            session != null &&
            controller.CurrentPhase == MatchPhase.Attack &&
            session.Chain.AttackerId == controller.Match.ActivePlayerId &&
            session.Chain.TurnNumber == controller.TurnNumber &&
            session.Chain.RoundNumber == controller.RoundNumber;

        private AutomaticResolutionResult ClassifyAttackOperation<T>(
            AutomaticResolutionOperation operation,
            AttackResolutionCommandResult<T> result,
            bool retryableFinalization = false)
            where T : struct
        {
            AutomaticResolutionOutcome outcome;
            if (result.IsMatchCompleted || controller.Status == MatchStatus.Completed)
                outcome = AutomaticResolutionOutcome.MatchCompleted;
            else if (result.Outcome == MatchCommandOutcome.PendingReaction)
                outcome = AutomaticResolutionOutcome.AwaitingReaction;
            else if (controller.HasPendingVictory)
                outcome = AutomaticResolutionOutcome.RetryRequired;
            else if (result.SequenceEnded)
            {
                // An insufficient-resource interruption can report
                // PhaseRejected even though cleanup and phase advance
                // succeeded. The sequence evidence is authoritative.
                if (result.AttackPhaseCompleted ||
                    controller.CurrentPhase != MatchPhase.Attack)
                    outcome = AutomaticResolutionOutcome.Progressed;
                else if (!result.SequenceResult.EndedByDefeat &&
                         !controller.IsResolving)
                    outcome = AutomaticResolutionOutcome.RetryRequired;
                else
                    outcome = AutomaticResolutionOutcome.IntegrityRecoveryRequired;
            }
            else if (result.Success)
                outcome = AutomaticResolutionOutcome.Progressed;
            else if (retryableFinalization &&
                     result.StateAfter == AttackChainResolutionState.AwaitingFinalization)
                outcome = AutomaticResolutionOutcome.RetryRequired;
            else
                outcome = AutomaticResolutionOutcome.IntegrityRecoveryRequired;

            return new AutomaticResolutionResult(outcome, operation, result.Outcome);
        }

        private static AutomaticResolutionResult Integrity(
            AutomaticResolutionOperation operation = AutomaticResolutionOperation.None) =>
            new AutomaticResolutionResult(AutomaticResolutionOutcome.IntegrityRecoveryRequired, operation);
    }
}

