namespace StrikeKings.Core
{
    public readonly struct ResourceTransactionResult
    {
        public bool Success { get; }

        public ResourceTransactionType Type { get; }

        public int OwnerId { get; }

        public int EnergyBefore { get; }

        public int EnergyAfter { get; }

        public int DurabilityBefore { get; }

        public int DurabilityAfter { get; }

        public bool DefeatPrevented { get; }

        public bool IsDefeated { get; }

        public int EnergySpent =>
            EnergyBefore > EnergyAfter
                ? EnergyBefore - EnergyAfter
                : 0;

        public int EnergyGained =>
            EnergyAfter > EnergyBefore
                ? EnergyAfter - EnergyBefore
                : 0;

        public int DurabilityLost =>
            DurabilityBefore > DurabilityAfter
                ? DurabilityBefore - DurabilityAfter
                : 0;

        public int DurabilityRecovered =>
            DurabilityAfter > DurabilityBefore
                ? DurabilityAfter - DurabilityBefore
                : 0;

        internal ResourceTransactionResult(
            bool success,
            ResourceTransactionType type,
            int ownerId,
            int energyBefore,
            int energyAfter,
            int durabilityBefore,
            int durabilityAfter,
            bool defeatPrevented,
            bool isDefeated)
        {
            Success = success;
            Type = type;
            OwnerId = ownerId;
            EnergyBefore = energyBefore;
            EnergyAfter = energyAfter;
            DurabilityBefore = durabilityBefore;
            DurabilityAfter = durabilityAfter;
            DefeatPrevented = defeatPrevented;
            IsDefeated = isDefeated;
        }
    }
}