using System;

namespace StrikeKings.Core
{
    public sealed class DurabilitySystem
    {
        public int OwnerId { get; }

        public int MaxDurability { get; }

        public int CurrentDurability { get; private set; }

        public DurabilityState State { get; private set; }

        public float DurabilityPercentage =>
            (float)CurrentDurability / MaxDurability;

        public bool IsActive =>
            State == DurabilityState.Active;

        public bool IsDefeatPending =>
            State == DurabilityState.DefeatPending;

        public bool IsDefeated =>
            State == DurabilityState.Defeated;

        public bool IsAtMaximum =>
            CurrentDurability == MaxDurability;

        public int MissingDurability =>
            MaxDurability - CurrentDurability;

        public DurabilitySystem(FighterInstance fighter)
        {
            if (fighter == null)
            {
                throw new ArgumentNullException(
                    nameof(fighter));
            }

            if (fighter.MaxDurability <= 0 ||
                fighter.StartingDurability <= 0 ||
                fighter.StartingDurability >
                fighter.MaxDurability)
            {
                throw new ArgumentException(
                    "Fighter has invalid Durability values.",
                    nameof(fighter));
            }

            OwnerId = fighter.OwnerId;

            MaxDurability = fighter.MaxDurability;

            CurrentDurability =
                fighter.StartingDurability;

            State = DurabilityState.Active;
        }

        internal int ApplyDamage(int amount)
        {
            if (GameplayObserverMutationGuard.IsActive) return 0;
            ValidateAmount(amount);

            if (!IsActive || amount == 0)
                return 0;

            int actualDamage = Math.Min(
                amount,
                CurrentDurability);

            CurrentDurability -= actualDamage;

            if (CurrentDurability == 0)
            {
                State = DurabilityState.DefeatPending;
            }

            return actualDamage;
        }

        internal int RestoreDurability(int amount)
        {
            if (GameplayObserverMutationGuard.IsActive) return 0;
            ValidateAmount(amount);

            if (!IsActive || amount == 0)
                return 0;

            int actualRecovery = Math.Min(
                amount,
                MissingDurability);

            CurrentDurability += actualRecovery;

            return actualRecovery;
        }

        internal bool TryPreventDefeat(
            int resultingDurability)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (resultingDurability <= 0 ||
                resultingDurability > MaxDurability)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(resultingDurability));
            }

            if (!IsDefeatPending)
                return false;

            CurrentDurability = resultingDurability;

            State = DurabilityState.Active;

            return true;
        }

        internal bool TryFinalizeDefeat()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!IsDefeatPending)
                return false;

            State = DurabilityState.Defeated;

            return true;
        }

        private static void ValidateAmount(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(amount));
            }
        }
    }
}
