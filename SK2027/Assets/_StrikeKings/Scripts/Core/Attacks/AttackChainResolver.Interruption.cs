namespace StrikeKings.Core
{
    public sealed partial class AttackChainResolver
    {
        internal AttackChainInterruptionResult TryInterruptSequence(
            AttackChainResolutionSession session)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return new AttackChainInterruptionResult(AttackChainInterruptionOutcome.InvalidState);
            if (!IsOwnedSession(session))
            {
                return new AttackChainInterruptionResult(
                    AttackChainInterruptionOutcome.InvalidSession);
            }

            if (session.State != AttackChainResolutionState.Ready ||
                !session.Chain.IsActive)
            {
                return new AttackChainInterruptionResult(
                    AttackChainInterruptionOutcome.InvalidState);
            }

            try
            {
                AttackSequenceTerminationReason reason =
                    Match.PlayerOne.IsDefeated ||
                    Match.PlayerTwo.IsDefeated
                        ? AttackSequenceTerminationReason.Defeat
                        : AttackSequenceTerminationReason.ExplicitInterruption;

                AttackSequenceCleanupResult cleaned =
                    CleanupSession(session, reason);

                if (!cleaned.Success)
                {
                    return new AttackChainInterruptionResult(
                        AttackChainInterruptionOutcome.CleanupFailed,
                        cleaned);
                }

                return new AttackChainInterruptionResult(
                    AttackChainInterruptionOutcome.Interrupted,
                    cleaned,
                    session.SequenceResult);
            }
            catch
            {
                session.State =
                    AttackChainResolutionState.Failed;

                throw;
            }
        }
    }
}
