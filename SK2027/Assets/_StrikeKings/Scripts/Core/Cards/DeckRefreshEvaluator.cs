using System;

namespace StrikeKings.Core
{
    public static class DeckRefreshEvaluator
    {
        public const int EnergyCost = 1;

        public const int DurabilityCost = 5;

        public static DeckRefreshEvaluation Evaluate(
            int remainingDrawDemand,
            int deckCount,
            int discardCount,
            int currentEnergy,
            int currentDurability)
        {
            ValidateNonNegative(
                remainingDrawDemand,
                nameof(remainingDrawDemand));

            ValidateNonNegative(
                deckCount,
                nameof(deckCount));

            ValidateNonNegative(
                discardCount,
                nameof(discardCount));

            ValidateNonNegative(
                currentEnergy,
                nameof(currentEnergy));

            ValidateNonNegative(
                currentDurability,
                nameof(currentDurability));

            if (remainingDrawDemand == 0)
            {
                return new DeckRefreshEvaluation(
                    DeckRefreshStatus.NoDrawDemand);
            }

            if (currentDurability == 0)
            {
                return new DeckRefreshEvaluation(
                    DeckRefreshStatus.PlayerDefeated);
            }

            if (deckCount > 0)
            {
                return new DeckRefreshEvaluation(
                    DeckRefreshStatus.DeckNotEmpty);
            }

            if (discardCount == 0)
            {
                return new DeckRefreshEvaluation(
                    DeckRefreshStatus.DiscardEmpty);
            }

            if (currentEnergy >= EnergyCost)
            {
                return new DeckRefreshEvaluation(
                    DeckRefreshStatus.Eligible,
                    DeckRefreshCostType.Energy,
                    EnergyCost);
            }

            return new DeckRefreshEvaluation(
                DeckRefreshStatus.Eligible,
                DeckRefreshCostType.Durability,
                DurabilityCost,
                currentDurability <= DurabilityCost);
        }

        private static void ValidateNonNegative(
            int value,
            string parameterName)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName);
            }
        }
    }
}