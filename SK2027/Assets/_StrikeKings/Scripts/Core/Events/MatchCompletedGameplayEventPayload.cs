using System;

namespace StrikeKings.Core
{
    public sealed class MatchCompletedGameplayEventPayload
        : GameplayEventPayload
    {
        public int WinnerPlayerIndex { get; }

        public int LoserPlayerIndex =>
            1 - WinnerPlayerIndex;

        public string VictoryReason { get; }

        public int TotalTurns { get; }

        public int TotalRounds { get; }

        public MatchCompletedGameplayEventPayload(
            int winnerPlayerIndex,
            string victoryReason,
            int totalTurns,
            int totalRounds)
        {
            if (winnerPlayerIndex < 0 ||
                winnerPlayerIndex > 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(winnerPlayerIndex));
            }

            if (string.IsNullOrWhiteSpace(victoryReason))
            {
                throw new ArgumentException(
                    "Victory reason is required.",
                    nameof(victoryReason));
            }

            if (totalTurns < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(totalTurns));
            }

            if (totalRounds < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(totalRounds));
            }

            WinnerPlayerIndex = winnerPlayerIndex;
            VictoryReason = victoryReason;
            TotalTurns = totalTurns;
            TotalRounds = totalRounds;
        }
    }
}