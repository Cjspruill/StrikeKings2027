using System;

namespace StrikeKings.Core
{
    public sealed class MatchStartedGameplayEventPayload
        : GameplayEventPayload
    {
        public int Seed { get; }

        public string MatchMode { get; }

        public int OpeningPlayerIndex { get; }

        public string PlayerOneFighterId { get; }

        public string PlayerTwoFighterId { get; }

        public MatchStartedGameplayEventPayload(
            int seed,
            string matchMode,
            int openingPlayerIndex,
            string playerOneFighterId,
            string playerTwoFighterId)
        {
            if (string.IsNullOrWhiteSpace(matchMode))
            {
                throw new ArgumentException(
                    "Match mode is required.",
                    nameof(matchMode));
            }

            if (openingPlayerIndex < 0 ||
                openingPlayerIndex > 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(openingPlayerIndex));
            }

            if (string.IsNullOrWhiteSpace(playerOneFighterId))
            {
                throw new ArgumentException(
                    "Player one fighter ID is required.",
                    nameof(playerOneFighterId));
            }

            if (string.IsNullOrWhiteSpace(playerTwoFighterId))
            {
                throw new ArgumentException(
                    "Player two fighter ID is required.",
                    nameof(playerTwoFighterId));
            }

            Seed = seed;
            MatchMode = matchMode;
            OpeningPlayerIndex = openingPlayerIndex;
            PlayerOneFighterId = playerOneFighterId;
            PlayerTwoFighterId = playerTwoFighterId;
        }
    }
}