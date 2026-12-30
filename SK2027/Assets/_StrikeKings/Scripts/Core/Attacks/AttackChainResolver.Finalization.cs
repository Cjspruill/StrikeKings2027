namespace StrikeKings.Core
{
    public sealed partial class AttackChainResolver
    {
        internal AttackChainFinalizationResult TryFinalizeCurrentAttempt(
            AttackChainResolutionSession session)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return new AttackChainFinalizationResult(AttackChainFinalizationOutcome.InvalidState);
            if (!IsOwnedSession(session))
            {
                return new AttackChainFinalizationResult(
                    AttackChainFinalizationOutcome.InvalidSession);
            }

            if (session.State !=
                    AttackChainResolutionState.AwaitingFinalization ||
                session.CurrentAttackResult == null)
            {
                return new AttackChainFinalizationResult(
                    AttackChainFinalizationOutcome.InvalidState);
            }

            if (session.IsCurrentFinisherActivationInProgress)
            {
                return new AttackChainFinalizationResult(
                    AttackChainFinalizationOutcome
                        .FinalizationPending);
            }

            session.State =
                AttackChainResolutionState.FinalizingAttempt;

            try
            {
                AttackAttemptFinalizationResult finalized =
                    finalization.TryFinalize(
                        session.Chain,
                        session.CurrentAttackResult);

                session.LastFinalization = finalized;

                if (!finalized.Success)
                {
                    return HandleRejectedFinalization(
                        session,
                        finalized);
                }

                session.RecordFinalizedAttack(finalized.Attack);

                if (Match.PlayerOne.IsDefeated ||
                    Match.PlayerTwo.IsDefeated)
                {
                    return FinalizeSequenceCleanup(
                        session,
                        finalized,
                        AttackSequenceTerminationReason.Defeat);
                }

                if (finalized.SequenceCompleted)
                {
                    return FinalizeSequenceCleanup(
                        session,
                        finalized,
                        AttackSequenceTerminationReason.Completed);
                }

                if (!finalized.CanContinue)
                {
                    session.State =
                        AttackChainResolutionState.Failed;

                    return new AttackChainFinalizationResult(
                        AttackChainFinalizationOutcome.FinalizationFailed,
                        finalized);
                }

                session.ClearCurrentAttempt();

                session.State =
                    AttackChainResolutionState.Ready;

                return new AttackChainFinalizationResult(
                    AttackChainFinalizationOutcome.ReadyForNextAttempt,
                    finalized);
            }
            catch
            {
                session.State =
                    AttackChainResolutionState.Failed;

                throw;
            }
        }

        private static AttackChainFinalizationResult
            HandleRejectedFinalization(
                AttackChainResolutionSession session,
                AttackAttemptFinalizationResult finalized)
        {
            bool canRetry =
                finalized.Outcome ==
                    AttackAttemptFinalizationOutcome.OtherResolutionPending ||
                finalized.Outcome ==
                    AttackAttemptFinalizationOutcome.TransferRejected;

            session.State = canRetry
                ? AttackChainResolutionState.AwaitingFinalization
                : AttackChainResolutionState.Failed;

            return new AttackChainFinalizationResult(
                canRetry
                    ? AttackChainFinalizationOutcome.FinalizationPending
                    : AttackChainFinalizationOutcome.FinalizationFailed,
                finalized);
        }

        private AttackChainFinalizationResult FinalizeSequenceCleanup(
            AttackChainResolutionSession session,
            AttackAttemptFinalizationResult finalized,
            AttackSequenceTerminationReason reason)
        {
            AttackSequenceCleanupResult cleaned =
                CleanupSession(session, reason);

            if (!cleaned.Success)
            {
                return new AttackChainFinalizationResult(
                    AttackChainFinalizationOutcome.CleanupFailed,
                    finalized,
                    cleaned);
            }

            AttackChainFinalizationOutcome outcome =
                session.State == AttackChainResolutionState.Completed
                    ? AttackChainFinalizationOutcome.SequenceCompleted
                    : AttackChainFinalizationOutcome.SequenceInterrupted;

            return new AttackChainFinalizationResult(
                outcome,
                finalized,
                cleaned);
        }
    }
}
