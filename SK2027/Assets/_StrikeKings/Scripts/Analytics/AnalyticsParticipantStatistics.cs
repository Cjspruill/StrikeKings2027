using System;

namespace StrikeKings.Analytics
{
    public sealed class AnalyticsParticipantStatistics
    {
        public int PlayerIndex { get; }
        public int FinalDurability { get; }
        public int FinalEnergy { get; }

        public int AttacksAttempted { get; }
        public int AttacksLanded { get; }
        public int AttacksMissed { get; }

        public int DamageDealt { get; }
        public int DamageReceived { get; }

        public int EnergyGained { get; }
        public int EnergySpent { get; }

        public int CardsDrawn { get; }
        public int CardsDiscarded { get; }
        public int DeckRefreshes { get; }

        public double AttackHitRate =>
            AttacksAttempted == 0
                ? 0d
                : (double)AttacksLanded / AttacksAttempted;

        public AnalyticsParticipantStatistics(
            int playerIndex,
            int finalDurability,
            int finalEnergy,
            int attacksAttempted,
            int attacksLanded,
            int attacksMissed,
            int damageDealt,
            int damageReceived,
            int energyGained,
            int energySpent,
            int cardsDrawn,
            int cardsDiscarded,
            int deckRefreshes)
        {
            if (playerIndex < 0 || playerIndex > 1)
                throw new ArgumentOutOfRangeException(
                    nameof(playerIndex));

            ValidateNonNegative(
                finalDurability, nameof(finalDurability));

            ValidateNonNegative(
                finalEnergy, nameof(finalEnergy));

            ValidateNonNegative(
                attacksAttempted, nameof(attacksAttempted));

            ValidateNonNegative(
                attacksLanded, nameof(attacksLanded));

            ValidateNonNegative(
                attacksMissed, nameof(attacksMissed));

            ValidateNonNegative(
                damageDealt, nameof(damageDealt));

            ValidateNonNegative(
                damageReceived, nameof(damageReceived));

            ValidateNonNegative(
                energyGained, nameof(energyGained));

            ValidateNonNegative(
                energySpent, nameof(energySpent));

            ValidateNonNegative(
                cardsDrawn, nameof(cardsDrawn));

            ValidateNonNegative(
                cardsDiscarded, nameof(cardsDiscarded));

            ValidateNonNegative(
                deckRefreshes, nameof(deckRefreshes));

            if ((long)attacksLanded + attacksMissed
                != attacksAttempted)
            {
                throw new ArgumentException(
                    "Landed and missed attacks must equal " +
                    "total attempted attacks.",
                    nameof(attacksAttempted));
            }

            PlayerIndex = playerIndex;
            FinalDurability = finalDurability;
            FinalEnergy = finalEnergy;

            AttacksAttempted = attacksAttempted;
            AttacksLanded = attacksLanded;
            AttacksMissed = attacksMissed;

            DamageDealt = damageDealt;
            DamageReceived = damageReceived;

            EnergyGained = energyGained;
            EnergySpent = energySpent;

            CardsDrawn = cardsDrawn;
            CardsDiscarded = cardsDiscarded;
            DeckRefreshes = deckRefreshes;
        }

        private static void ValidateNonNegative(
            int value,
            string parameterName)
        {
            if (value < 0)
                throw new ArgumentOutOfRangeException(
                    parameterName);
        }
    }
}