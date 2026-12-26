using System;

namespace StrikeKings.Core
{
    public static class AttackEnergyCostEvaluator
    {
        public static AttackEnergyCostEvaluation Evaluate(
            int baseCost,
            int availableEnergy,
            int fighterCostModifier = 0,
            int effectCostModifier = 0)
        {
            if (baseCost < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(baseCost));
            }

            if (availableEnergy < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(availableEnergy));
            }

            long rawCost =
                (long)baseCost +
                fighterCostModifier +
                effectCostModifier;

            long effectiveCost = Math.Max(0L, rawCost);

            return new AttackEnergyCostEvaluation(
                baseCost,
                fighterCostModifier,
                effectCostModifier,
                availableEnergy,
                rawCost,
                effectiveCost);
        }
    }
}