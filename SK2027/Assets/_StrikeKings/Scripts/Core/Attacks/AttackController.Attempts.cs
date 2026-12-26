namespace StrikeKings.Core
{
    public sealed partial class AttackController
    {
        private bool OwnsSession(
            AttackChainResolutionSession session)
        {
            return session != null &&
                   ReferenceEquals(ActiveSession, session);
        }

        private bool CanExecuteAttemptOperation =>
            !isDeclaringSequence &&
            !isExecutingAttemptOperation;

        internal AttackChainBeginAttemptResult TryBeginNextAttempt(
            AttackChainResolutionSession session,
            int expectedAttemptIndex,
            int effectCostModifier = 0,
            int thresholdModifier = 0,
            int effectRollModifier = 0,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            if (!OwnsSession(session))
            {
                return new AttackChainBeginAttemptResult(
                    AttackChainBeginOutcome.InvalidSession);
            }

            if (!CanExecuteAttemptOperation ||
                session.State != AttackChainResolutionState.Ready ||
                session.Chain.ResolvedAttemptCount != expectedAttemptIndex)
            {
                return new AttackChainBeginAttemptResult(
                    AttackChainBeginOutcome.InvalidState);
            }

            isExecutingAttemptOperation = true;

            try
            {
                return chains.TryBeginNextAttempt(
                    session,
                    effectCostModifier,
                    thresholdModifier,
                    effectRollModifier,
                    burnOutActive,
                    stunnedActive);
            }
            finally
            {
                isExecutingAttemptOperation = false;
            }
        }

        internal AttackChainContactResult TryResolveContact(
            AttackChainResolutionSession session,
            AttackAttemptExecution expectedExecution,
            AttackDefenseReaction defenseReaction =
                AttackDefenseReaction.None,
            int effectDamageModifier = 0,
            bool halveDamage = false,
            bool authorizedBiteDown = false)
        {
            if (!OwnsSession(session))
            {
                return new AttackChainContactResult(
                    AttackChainContactOutcome.InvalidSession);
            }

            if (!CanExecuteAttemptOperation ||
                session.State != AttackChainResolutionState.AwaitingContact ||
                expectedExecution == null ||
                !ReferenceEquals(
                    session.CurrentExecution,
                    expectedExecution))
            {
                return new AttackChainContactResult(
                    AttackChainContactOutcome.InvalidState);
            }

            isExecutingAttemptOperation = true;

            try
            {
                return chains.TryResolveContact(
                    session,
                    defenseReaction,
                    effectDamageModifier,
                    halveDamage,
                    authorizedBiteDown);
            }
            finally
            {
                isExecutingAttemptOperation = false;
            }
        }

        internal AttackChainFinalizationResult TryFinalizeCurrentAttempt(
            AttackChainResolutionSession session,
            AttackResult expectedAttack)
        {
            if (!OwnsSession(session))
            {
                return new AttackChainFinalizationResult(
                    AttackChainFinalizationOutcome.InvalidSession);
            }

            if (!CanExecuteAttemptOperation ||
                session.State !=
                    AttackChainResolutionState.AwaitingFinalization ||
                expectedAttack == null ||
                !ReferenceEquals(
                    session.CurrentAttackResult,
                    expectedAttack))
            {
                return new AttackChainFinalizationResult(
                    AttackChainFinalizationOutcome.InvalidState);
            }

            isExecutingAttemptOperation = true;

            try
            {
                return chains.TryFinalizeCurrentAttempt(session);
            }
            finally
            {
                isExecutingAttemptOperation = false;
            }
        }

        internal AttackChainInterruptionResult TryInterruptSequence(
            AttackChainResolutionSession session,
            int expectedResolvedAttemptCount)
        {
            if (!OwnsSession(session))
            {
                return new AttackChainInterruptionResult(
                    AttackChainInterruptionOutcome.InvalidSession);
            }

            if (!CanExecuteAttemptOperation ||
                session.State != AttackChainResolutionState.Ready ||
                session.Chain.ResolvedAttemptCount !=
                    expectedResolvedAttemptCount)
            {
                return new AttackChainInterruptionResult(
                    AttackChainInterruptionOutcome.InvalidState);
            }

            isExecutingAttemptOperation = true;

            try
            {
                return chains.TryInterruptSequence(session);
            }
            finally
            {
                isExecutingAttemptOperation = false;
            }
        }
    }
}