using System;

namespace StrikeKings.Analytics
{
    public sealed class AnalyticsMatchOutcome
    {
        public int WinnerPlayerIndex { get; }
        public string VictoryReason { get; }
        public int TotalTurns { get; }
        public int TotalRounds { get; }
        public DateTimeOffset CompletedAtUtc { get; }

        public AnalyticsMatchOutcome(
            int winnerPlayerIndex,
            string victoryReason,
            int totalTurns,
            int totalRounds,
            DateTimeOffset completedAt)
        {
            if (winnerPlayerIndex < 0 || winnerPlayerIndex > 1)
                throw new ArgumentOutOfRangeException(
                    nameof(winnerPlayerIndex));

            if (string.IsNullOrWhiteSpace(victoryReason))
                throw new ArgumentException(
                    "Victory reason is required.",
                    nameof(victoryReason));

            if (totalTurns < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(totalTurns));

            if (totalRounds < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(totalRounds));

            WinnerPlayerIndex = winnerPlayerIndex;
            VictoryReason = victoryReason;
            TotalTurns = totalTurns;
            TotalRounds = totalRounds;
            CompletedAtUtc = completedAt.ToUniversalTime();
        }
    }
}