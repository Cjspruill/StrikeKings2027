using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // A detached, immutable projection, not an actual spend or a gameplay
    // reservation token. A zero-card projection describes an empty draft.
    public readonly struct AttackSequenceEnergyEvaluation
    {
        public int CardCount { get; }
        public int AvailableEnergy { get; }
        public long RequiredEnergy { get; }
        public AttackEnergyCostEvaluation? InitialCost { get; }
        public int? FirstUnaffordableIndex { get; }

        public bool CanAfford => RequiredEnergy <= AvailableEnergy;

        public int RemainingEnergy =>
            CanAfford ? AvailableEnergy - (int)RequiredEnergy : 0;

        public long EnergyShortfall =>
            CanAfford ? 0L : RequiredEnergy - AvailableEnergy;

        internal AttackSequenceEnergyEvaluation(
            int cardCount, int availableEnergy, long requiredEnergy,
            AttackEnergyCostEvaluation? initialCost, int? firstUnaffordableIndex)
        {
            CardCount = cardCount;
            AvailableEnergy = availableEnergy;
            RequiredEnergy = requiredEnergy;
            InitialCost = initialCost;
            FirstUnaffordableIndex = firstUnaffordableIndex;
        }
    }

    public static class AttackSequenceEnergyEvaluator
    {
        // Only guaranteed cost modifiers belong here. Flow applies to the
        // current attack phase; Titan modifies every ordinary attack.
        // Never subtract hypothetical preserved energy on a future miss.
        public static AttackSequenceEnergyEvaluation Evaluate(
            IReadOnlyList<int> baseCosts, int availableEnergy,
            int fighterCostModifier = 0, int effectCostModifier = 0)
        {
            if (baseCosts == null)
                throw new ArgumentNullException(nameof(baseCosts));
            if (baseCosts.Count > AttackSequenceSelection.MaximumCardCount)
                throw new ArgumentOutOfRangeException(nameof(baseCosts));
            if (availableEnergy < 0)
                throw new ArgumentOutOfRangeException(nameof(availableEnergy));

            long required = 0L;
            int? firstUnaffordable = null;
            AttackEnergyCostEvaluation? initialCost = null;

            for (int i = 0; i < baseCosts.Count; i++)
            {
                // All costs individually floor at zero. The long total
                // cannot overflow with at most three int-valued modifiers.
                int remaining = required >= availableEnergy
                    ? 0 : availableEnergy - (int)required;
                var cost = AttackEnergyCostEvaluator.Evaluate(
                    baseCosts[i], remaining, fighterCostModifier, effectCostModifier);

                if (i == 0)
                    initialCost = cost;

                required += cost.EffectiveCost;

                if (!firstUnaffordable.HasValue && required > availableEnergy)
                    firstUnaffordable = i;
            }

            return new AttackSequenceEnergyEvaluation(
                baseCosts.Count, availableEnergy, required,
                initialCost, firstUnaffordable);
        }
    }
}
