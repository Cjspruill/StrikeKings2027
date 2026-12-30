namespace StrikeKings.Core
{
    public sealed partial class EffectInstance
    {
        private bool hasConsumedSideStepDefense;

        public bool IsAttackBoundDefense =>
            Special == SpecialType.Evade ||
            Special == SpecialType.Block ||
            Special == SpecialType.PerfectBlock ||
            Special == SpecialType.SideStep;

        public bool HasConsumedDefenseUse =>
            Special == SpecialType.SideStep
                ? hasConsumedSideStepDefense
                : IsAttackBoundDefense &&
                    HasConsumedSingleUse;

        public bool HasRemainingDefenseUse =>
            IsActive &&
            IsAttackBoundDefense &&
            BoundSequenceId.HasValue &&
            BoundAttemptIndex.HasValue &&
            !HasConsumedDefenseUse;

        public bool MatchesIncomingAttack(
            int defenderId,
            int turnNumber,
            int roundNumber,
            int sequenceId,
            int attemptIndex)
        {
            return HasRemainingDefenseUse &&
                   defenderId == OwnerId &&
                   turnNumber == ActivationTurnNumber &&
                   roundNumber == ActivationRoundNumber &&
                   sequenceId == BoundSequenceId &&
                   attemptIndex == BoundAttemptIndex;
        }

        internal bool TryConsumeDefenseUse()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!HasRemainingDefenseUse)
                return false;

            if (Special == SpecialType.SideStep)
            {
                hasConsumedSideStepDefense = true;

                return true;
            }

            return TryConsumeSingleUse();
        }
    }
}
