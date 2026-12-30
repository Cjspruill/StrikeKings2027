namespace StrikeKings.Core
{
    public sealed partial class EffectInstance
    {
        private int? boundTurnNumber;

        public bool IsExpired { get; private set; }

        public bool HasConsumedSingleUse
        {
            get;
            private set;
        }

        public int? BoundSequenceId
        {
            get;
            private set;
        }

        public int? BoundAttemptIndex
        {
            get;
            private set;
        }

        public int? ProtectedChainId
        {
            get;
            private set;
        }

        public bool IsActive => !IsExpired;

        public int? BoundTurnNumber =>
            Lifetime switch
            {
                EffectLifetime.CurrentTurnEnd or
                EffectLifetime.CurrentAttackPhaseEnd or
                EffectLifetime.CurrentAttackEnd =>
                    ActivationTurnNumber,

                _ => boundTurnNumber
            };

        public bool HasProtectedChain =>
            ProtectedChainId.HasValue;

        public bool IsSingleUseEffect =>
            Special == SpecialType.Evade ||
            Special == SpecialType.Block ||
            Special == SpecialType.PerfectBlock ||
            Special == SpecialType.Calculate ||
            Special == SpecialType.SideStep ||
            Special == SpecialType.AdrenalineRush ||
            Finisher == FinisherType.Staggered ||
            (
                Special == SpecialType.FightOrFlight &&
                Choice == FightOrFlightChoice.Fight
            );

        public bool HasRemainingSingleUse =>
            IsSingleUseEffect &&
            IsActive &&
            !HasConsumedSingleUse;

        internal bool TryBindLifetimeTurn(
            int affectedPlayerId,
            int turnNumber)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!IsActive ||
                affectedPlayerId != OwnerId ||
                BoundTurnNumber.HasValue ||
                turnNumber <= 0)
            {
                return false;
            }

            switch (Lifetime)
            {
                case EffectLifetime
                    .NextEligibleOwnerAttackPhaseEnd:

                    if (turnNumber < ActivationTurnNumber)
                        return false;

                    break;

                case EffectLifetime.NextAffectedTurnEnd:

                case EffectLifetime
                    .NextAffectedAttackPhaseEnd:

                    if (turnNumber <= ActivationTurnNumber)
                        return false;

                    break;

                default:
                    return false;
            }

            boundTurnNumber = turnNumber;

            return true;
        }

        internal bool TryBindCurrentAttack(
    int defenderId,
    int turnNumber,
    int sequenceId,
    int attemptIndex)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!IsActive ||
                !IsAttackBoundDefense ||
                defenderId != OwnerId ||
                turnNumber != ActivationTurnNumber ||
                BoundSequenceId.HasValue ||
                sequenceId <= 0 ||
                attemptIndex < 0 ||
                attemptIndex >= 3)
            {
                return false;
            }

            BoundSequenceId = sequenceId;
            BoundAttemptIndex = attemptIndex;

            return true;
        }

        internal bool TryBindProtectedChain(
            int defenderId,
            int turnNumber,
            int roundNumber,
            int sequenceId,
            int chainId)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!IsActive ||
                Lifetime !=
                    EffectLifetime.ProtectedChainOrRoundEnd ||
                defenderId != OwnerId ||
                HasProtectedChain ||
                turnNumber < ActivationTurnNumber ||
                roundNumber != ActivationRoundNumber ||
                sequenceId <= 0 ||
                chainId <= 0)
            {
                return false;
            }

            boundTurnNumber = turnNumber;
            BoundSequenceId = sequenceId;
            ProtectedChainId = chainId;

            return true;
        }

        public bool MatchesProtectedChain(
            int defenderId,
            int turnNumber,
            int roundNumber,
            int sequenceId,
            int chainId)
        {
            return IsActive &&
                   HasProtectedChain &&
                   defenderId == OwnerId &&
                   BoundTurnNumber == turnNumber &&
                   ActivationRoundNumber == roundNumber &&
                   BoundSequenceId == sequenceId &&
                   ProtectedChainId == chainId;
        }

        internal bool TryConsumeSingleUse()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!HasRemainingSingleUse ||
                !BoundTurnNumber.HasValue)
            {
                return false;
            }

            if (Lifetime == EffectLifetime.CurrentAttackEnd &&
                (!BoundSequenceId.HasValue ||
                 !BoundAttemptIndex.HasValue))
            {
                return false;
            }

            HasConsumedSingleUse = true;

            return true;
        }

        internal bool TryExpire()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (IsExpired)
                return false;

            IsExpired = true;

            return true;
        }
    }
}
