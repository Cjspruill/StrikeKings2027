namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        // The exact retained evidence stays private to MatchController.
        // No participant can provide a player identity or victory evidence
        // to the automatic recovery path.
        internal AutomaticResolutionResult RetryAutomaticPendingOutcome()
        {
            int pendingCount = (HasPendingBeginDrawVictory ? 1 : 0) +
                (HasPendingCleanupExchangeVictory ? 1 : 0) +
                (HasPendingResourceVictory ? 1 : 0) +
                (HasPendingNowOrNeverResolution ? 1 : 0);

            if (pendingCount != 1 ||
                (pendingNowOrNeverEvidence != null &&
                 pendingAbortedNowOrNeverFinalization != null))
                return new AutomaticResolutionResult(
                    AutomaticResolutionOutcome.IntegrityRecoveryRequired);

            if (HasPendingBeginDrawVictory)
                return ClassifyAutomaticRecovery(AutomaticResolutionOperation.RetryBeginDrawVictory,
                    RetryPendingBeginDrawVictory(pendingBeginDrawVictory.PlayerId).Outcome);

            if (HasPendingCleanupExchangeVictory)
                return ClassifyAutomaticRecovery(AutomaticResolutionOperation.RetryCleanupExchangeVictory,
                    RetryPendingCleanupExchangeVictory(pendingCleanupExchangeVictory.PlayerId).Outcome);

            if (HasPendingResourceVictory)
                return ClassifyAutomaticRecovery(AutomaticResolutionOperation.RetryResourceVictory,
                    RetryPendingResourceVictory(pendingResourceVictoryPlayer.PlayerId).Outcome);

            int playerId = pendingNowOrNeverEvidence != null
                ? pendingNowOrNeverEvidence.PlayerId
                : pendingAbortedNowOrNeverFinalization.PlayerId;
            return ClassifyAutomaticRecovery(AutomaticResolutionOperation.RetryNowOrNeverOutcome,
                RetryPendingNowOrNeverResolution(playerId).Outcome);
        }

        internal AutomaticResolutionResult ResumeAutomaticCleanedAttackVictory(
            AttackChainResolutionSession session)
        {
            const AutomaticResolutionOperation operation =
                AutomaticResolutionOperation.ResolveCleanedAttackVictory;

            var sequence = session?.SequenceResult;
            if (GetPhaseCommandBlockReason().HasValue || HasPendingReactionDecision ||
                !ReferenceEquals(Attacks.ActiveSession, session) ||
                sequence == null || !sequence.EndedByDefeat ||
                !ReferenceEquals(sequence.Match, Match) ||
                !Match.HasCommittedOrdinaryAttackThisTurn ||
                Match.CurrentPhase != MatchPhase.Attack ||
                sequence.AttackerId != Match.ActivePlayerId ||
                sequence.TurnNumber != Match.TurnNumber ||
                sequence.RoundNumber != Match.RoundNumber ||
                !sequence.Cleanup.Success || !sequence.Cleanup.ResolutionReleased)
                return new AutomaticResolutionResult(
                    AutomaticResolutionOutcome.IntegrityRecoveryRequired, operation);

            isExecutingCommand = true;
            try
            {
                var victory = ResolveCleanedAttackVictory(session);
                return ClassifyAutomaticRecovery(operation,
                    victory?.Outcome ?? MatchCommandOutcome.InvalidContext);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        internal AutomaticResolutionResult ResumeAutomaticFinalizedNowOrNever()
        {
            const AutomaticResolutionOperation operation =
                AutomaticResolutionOperation.RetryNowOrNeverOutcome;
            var finalization = Match.CurrentNowOrNeverFinalization;
            if (GetPhaseCommandBlockReason().HasValue || HasPendingReactionDecision ||
                !Match.HasCommittedNowOrNeverThisTurn ||
                Match.CurrentPhase != MatchPhase.Attack ||
                finalization == null || finalization.PlayerId != Match.ActivePlayerId ||
                finalization.TurnNumber != Match.TurnNumber ||
                !ReferenceEquals(NowOrNeverCommitments.ActiveCommitment, finalization.Commitment) ||
                !finalization.Commitment.IsFinalized ||
                !ReferenceEquals(finalization.Commitment.Finalization, finalization))
                return new AutomaticResolutionResult(
                    AutomaticResolutionOutcome.IntegrityRecoveryRequired, operation);

            isExecutingCommand = true;
            try
            {
                var result = finalization.HasVictoryEvidence
                    ? DispatchNowOrNeverOutcome(finalization.VictoryEvidence)
                    : DispatchAbortedNowOrNeverOutcome(finalization);
                return ClassifyAutomaticRecovery(operation, result.Outcome);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        internal AutomaticResolutionResult ClassifyAutomaticRecovery(
            AutomaticResolutionOperation operation, MatchCommandOutcome outcome)
        {
            AutomaticResolutionOutcome status;
            if (outcome == MatchCommandOutcome.MatchCompleted || Status == MatchStatus.Completed)
                status = AutomaticResolutionOutcome.MatchCompleted;
            else if (outcome == MatchCommandOutcome.Completed ||
                     outcome == MatchCommandOutcome.PendingReaction)
                status = outcome == MatchCommandOutcome.PendingReaction
                    ? AutomaticResolutionOutcome.AwaitingReaction
                    : AutomaticResolutionOutcome.Progressed;
            else if (outcome == MatchCommandOutcome.InvalidContext ||
                     outcome == MatchCommandOutcome.ReactionAuthorityRequired)
                status = AutomaticResolutionOutcome.IntegrityRecoveryRequired;
            else if (outcome == MatchCommandOutcome.CommandInProgress)
                status = AutomaticResolutionOutcome.Busy;
            else if (HasPendingVictory || outcome == MatchCommandOutcome.ResolutionInProgress ||
                     (outcome == MatchCommandOutcome.PhaseRejected &&
                      (operation == AutomaticResolutionOperation.CompleteAttackPhase ||
                       operation == AutomaticResolutionOperation.RetryNowOrNeverCommitment)))
                status = AutomaticResolutionOutcome.RetryRequired;
            else
                status = AutomaticResolutionOutcome.IntegrityRecoveryRequired;

            return new AutomaticResolutionResult(status, operation, outcome);
        }
    }
}
