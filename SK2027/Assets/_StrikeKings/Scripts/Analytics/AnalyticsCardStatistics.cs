using System;

namespace StrikeKings.Analytics
{
    public sealed class AnalyticsCardStatistics
    {
        public int PlayerIndex { get; }
        public string CardId { get; }

        public int TimesDrawn { get; }
        public int TimesPlayed { get; }
        public int TimesDiscarded { get; }
        public int TimesResolved { get; }

        public int AttacksAttempted { get; }
        public int AttacksLanded { get; }
        public int AttacksMissed { get; }

        public int DamageDealt { get; }
        public int EnergySpent { get; }

        public double AttackHitRate =>
            AttacksAttempted == 0
                ? 0d
                : (double)AttacksLanded / AttacksAttempted;

        public double AverageDamagePerAttempt =>
            AttacksAttempted == 0
                ? 0d
                : (double)DamageDealt / AttacksAttempted;

        public double AverageDamagePerHit =>
            AttacksLanded == 0
                ? 0d
                : (double)DamageDealt / AttacksLanded;

        public double DamagePerEnergy =>
            EnergySpent == 0
                ? 0d
                : (double)DamageDealt / EnergySpent;

        public AnalyticsCardStatistics(
            int playerIndex,
            string cardId,
            int timesDrawn,
            int timesPlayed,
            int timesDiscarded,
            int timesResolved,
            int attacksAttempted,
            int attacksLanded,
            int attacksMissed,
            int damageDealt,
            int energySpent)
        {
            if (playerIndex < 0 || playerIndex > 1)
                throw new ArgumentOutOfRangeException(
                    nameof(playerIndex));

            if (string.IsNullOrWhiteSpace(cardId))
                throw new ArgumentException(
                    "Card ID is required.",
                    nameof(cardId));

            ValidateNonNegative(
                timesDrawn, nameof(timesDrawn));

            ValidateNonNegative(
                timesPlayed, nameof(timesPlayed));

            ValidateNonNegative(
                timesDiscarded, nameof(timesDiscarded));

            ValidateNonNegative(
                timesResolved, nameof(timesResolved));

            ValidateNonNegative(
                attacksAttempted, nameof(attacksAttempted));

            ValidateNonNegative(
                attacksLanded, nameof(attacksLanded));

            ValidateNonNegative(
                attacksMissed, nameof(attacksMissed));

            ValidateNonNegative(
                damageDealt, nameof(damageDealt));

            ValidateNonNegative(
                energySpent, nameof(energySpent));

            if ((long)attacksLanded + attacksMissed
                != attacksAttempted)
            {
                throw new ArgumentException(
                    "Landed and missed attacks must equal " +
                    "total attempted attacks.",
                    nameof(attacksAttempted));
            }

            PlayerIndex = playerIndex;
            CardId = cardId;

            TimesDrawn = timesDrawn;
            TimesPlayed = timesPlayed;
            TimesDiscarded = timesDiscarded;
            TimesResolved = timesResolved;

            AttacksAttempted = attacksAttempted;
            AttacksLanded = attacksLanded;
            AttacksMissed = attacksMissed;

            DamageDealt = damageDealt;
            EnergySpent = energySpent;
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