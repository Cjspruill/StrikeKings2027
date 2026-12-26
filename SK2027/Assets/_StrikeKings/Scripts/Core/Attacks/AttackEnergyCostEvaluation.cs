namespace StrikeKings.Core
{
    public readonly struct AttackEnergyCostEvaluation
    {
        public int BaseCost { get; }

        public int FighterCostModifier { get; }

        public int EffectCostModifier { get; }

        public int AvailableEnergy { get; }

        public long RawCost { get; }

        public long EffectiveCost { get; }

        public bool CanAfford =>
            AvailableEnergy >= EffectiveCost;

        public bool IsFree =>
            EffectiveCost == 0;

        public long EnergyShortfall =>
            CanAfford
                ? 0L
                : EffectiveCost - AvailableEnergy;

        public int? AffordableCost =>
            CanAfford
                ? (int)EffectiveCost
                : (int?)null;

        internal AttackEnergyCostEvaluation(
            int baseCost,
            int fighterCostModifier,
            int effectCostModifier,
            int availableEnergy,
            long rawCost,
            long effectiveCost)
        {
            BaseCost = baseCost;
            FighterCostModifier = fighterCostModifier;
            EffectCostModifier = effectCostModifier;
            AvailableEnergy = availableEnergy;
            RawCost = rawCost;
            EffectiveCost = effectiveCost;
        }
    }
}