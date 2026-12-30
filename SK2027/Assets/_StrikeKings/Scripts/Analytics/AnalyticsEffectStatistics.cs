using System;

namespace StrikeKings.Analytics
{
    public sealed class AnalyticsEffectStatistics
    {
        public int PlayerIndex { get; }
        public string EffectId { get; }

        public int TimesApplied { get; }
        public int TimesRefreshed { get; }
        public int TimesTriggered { get; }
        public int TimesConsumed { get; }
        public int TimesExpired { get; }
        public int TimesRemoved { get; }

        public AnalyticsEffectStatistics(
            int playerIndex,
            string effectId,
            int timesApplied,
            int timesRefreshed,
            int timesTriggered,
            int timesConsumed,
            int timesExpired,
            int timesRemoved)
        {
            if (playerIndex < 0 || playerIndex > 1)
                throw new ArgumentOutOfRangeException(
                    nameof(playerIndex));

            if (string.IsNullOrWhiteSpace(effectId))
                throw new ArgumentException(
                    "Effect ID is required.",
                    nameof(effectId));

            ValidateNonNegative(
                timesApplied, nameof(timesApplied));

            ValidateNonNegative(
                timesRefreshed, nameof(timesRefreshed));

            ValidateNonNegative(
                timesTriggered, nameof(timesTriggered));

            ValidateNonNegative(
                timesConsumed, nameof(timesConsumed));

            ValidateNonNegative(
                timesExpired, nameof(timesExpired));

            ValidateNonNegative(
                timesRemoved, nameof(timesRemoved));

            PlayerIndex = playerIndex;
            EffectId = effectId;

            TimesApplied = timesApplied;
            TimesRefreshed = timesRefreshed;
            TimesTriggered = timesTriggered;
            TimesConsumed = timesConsumed;
            TimesExpired = timesExpired;
            TimesRemoved = timesRemoved;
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