namespace StrikeKings.Core
{
    public sealed partial class AttackChainResolver
    {
        internal AttackChainContactResult TryResolveContact(
            AttackChainResolutionSession session,
            AttackDefenseReaction defenseReaction =
                AttackDefenseReaction.None,
            int effectDamageModifier = 0,
            bool halveDamage = false,
            bool authorizedBiteDown = false)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return new AttackChainContactResult(AttackChainContactOutcome.InvalidState);
            if (!IsOwnedSession(session))
            {
                return new AttackChainContactResult(
                    AttackChainContactOutcome.InvalidSession);
            }

            if (session.State !=
                    AttackChainResolutionState.AwaitingContact ||
                session.CurrentExecution == null)
            {
                return new AttackChainContactResult(
                    AttackChainContactOutcome.InvalidState);
            }

            session.State =
                AttackChainResolutionState.ResolvingContact;

            try
            {
                AttackAttemptResolutionResult resolved =
                    execution.TryComplete(
                        session.Chain,
                        session.CurrentExecution,
                        defenseReaction,
                        effectDamageModifier,
                        halveDamage,
                        authorizedBiteDown);

                session.CurrentResolution = resolved;

                if (resolved.Outcome ==
                    AttackAttemptResolutionOutcome.InvalidReaction)
                {
                    session.State =
                        AttackChainResolutionState.AwaitingContact;

                    return new AttackChainContactResult(
                        AttackChainContactOutcome.InvalidReaction,
                        resolved);
                }

                if (!resolved.Success)
                {
                    return InterruptFailedContact(
                        session,
                        resolved);
                }

                session.CurrentAttackResult = resolved.Result;

                session.State =
                    AttackChainResolutionState.AwaitingFinalization;

                OnContactResolved?.Invoke(resolved.Result);

                return new AttackChainContactResult(
                    AttackChainContactOutcome.AwaitingFinalization,
                    resolved);
            }
            catch
            {
                session.State = AttackChainResolutionState.Failed;

                throw;
            }
        }

        private AttackChainContactResult InterruptFailedContact(
            AttackChainResolutionSession session,
            AttackAttemptResolutionResult resolution)
        {
            AttackSequenceTerminationReason reason;

            if (Match.PlayerOne.IsDefeated ||
                Match.PlayerTwo.IsDefeated)
            {
                reason = AttackSequenceTerminationReason.Defeat;
            }
            else if (resolution.Outcome ==
                    AttackAttemptResolutionOutcome.CostRejected &&
                HasInsufficientDeferredEnergy(session.CurrentExecution))
            {
                reason =
                    AttackSequenceTerminationReason.InsufficientEnergy;
            }
            else
            {
                reason =
                    AttackSequenceTerminationReason.AttemptRejected;
            }

            AttackSequenceCleanupResult cleanupResult =
                CleanupSession(session, reason);

            return new AttackChainContactResult(
                cleanupResult.Success
                    ? AttackChainContactOutcome.Interrupted
                    : AttackChainContactOutcome.CleanupFailed,
                resolution,
                cleanupResult);
        }

        private bool HasInsufficientDeferredEnergy(
            AttackAttemptExecution currentExecution)
        {
            if (currentExecution == null ||
                !currentExecution.CostAuthorization.RequiresDeferredPayment ||
                !currentExecution.CostAuthorization.AuthorizedCost.HasValue)
            {
                return false;
            }

            if (!Match.TryGetPlayer(
                currentExecution.Context.AttackerId,
                out PlayerState attacker))
            {
                return false;
            }

            return attacker.Energy.AvailableEnergy <
                currentExecution.CostAuthorization.AuthorizedCost.Value;
        }

        private AttackSequenceCleanupResult CleanupSession(
      AttackChainResolutionSession session,
      AttackSequenceTerminationReason reason)
        {
            session.State = AttackChainResolutionState.CleaningUp;

            AttackSequenceCleanupResult cleaned =
                cleanup.TryCleanup(session.Chain, reason);

            session.LastCleanup = cleaned;

            if (!cleaned.Success)
            {
                session.State = AttackChainResolutionState.Failed;
                return cleaned;
            }

            session.SequenceResult =
     new AttackSequenceResolutionResult(
         Match,
         session,
         cleaned);

            session.State = session.Chain.IsCompleted
                ? AttackChainResolutionState.Completed
                : AttackChainResolutionState.Interrupted;

            OnSequenceClosed?.Invoke(session);

            return cleaned;
        }
    }
}
