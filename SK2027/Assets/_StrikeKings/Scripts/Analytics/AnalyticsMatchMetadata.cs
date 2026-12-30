using System;

namespace StrikeKings.Analytics
{
    public sealed class AnalyticsMatchMetadata
    {
        public string GameVersion { get; }
        public string RulesVersion { get; }
        public DateTimeOffset StartedAtUtc { get; }
        public bool IsAutomatedPlaytest { get; }

        public AnalyticsParticipantRecord PlayerOne { get; }
        public AnalyticsParticipantRecord PlayerTwo { get; }

        public AnalyticsMatchMetadata(
            string gameVersion,
            string rulesVersion,
            DateTimeOffset startedAt,
            bool isAutomatedPlaytest,
            AnalyticsParticipantRecord playerOne,
            AnalyticsParticipantRecord playerTwo)
        {
            if (string.IsNullOrWhiteSpace(gameVersion))
                throw new ArgumentException(
                    "Game version is required.",
                    nameof(gameVersion));

            if (string.IsNullOrWhiteSpace(rulesVersion))
                throw new ArgumentException(
                    "Rules version is required.",
                    nameof(rulesVersion));

            if (playerOne == null)
                throw new ArgumentNullException(
                    nameof(playerOne));

            if (playerTwo == null)
                throw new ArgumentNullException(
                    nameof(playerTwo));

            if (playerOne.PlayerIndex != 0)
                throw new ArgumentException(
                    "Player one must have index zero.",
                    nameof(playerOne));

            if (playerTwo.PlayerIndex != 1)
                throw new ArgumentException(
                    "Player two must have index one.",
                    nameof(playerTwo));

            if (isAutomatedPlaytest &&
                (playerOne.ControllerType != "AI" ||
                 playerTwo.ControllerType != "AI"))
                throw new ArgumentException(
                    "Automated playtests require two AI participants.",
                    nameof(isAutomatedPlaytest));

            GameVersion = gameVersion;
            RulesVersion = rulesVersion;
            StartedAtUtc = startedAt.ToUniversalTime();
            IsAutomatedPlaytest = isAutomatedPlaytest;
            PlayerOne = playerOne;
            PlayerTwo = playerTwo;
        }
    }
}