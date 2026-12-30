using System;

namespace StrikeKings.Analytics
{
    public sealed class AnalyticsMatchRecord
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; }
        public Guid MatchId { get; }
        public int Seed { get; }

        public AnalyticsMatchMetadata Metadata { get; }
        public AnalyticsMatchOutcome Outcome { get; }

        public AnalyticsParticipantStatistics PlayerOneStatistics { get; }
        public AnalyticsParticipantStatistics PlayerTwoStatistics { get; }

        public AnalyticsCardStatisticsCollection CardStatistics { get; }

        public AnalyticsEffectStatisticsCollection EffectStatistics { get; }

        public AnalyticsReactionStatisticsCollection ReactionStatistics { get; }

        public TimeSpan Duration =>
            Outcome.CompletedAtUtc - Metadata.StartedAtUtc;

        public AnalyticsParticipantRecord Winner =>
            Outcome.WinnerPlayerIndex == 0
                ? Metadata.PlayerOne
                : Metadata.PlayerTwo;

        public AnalyticsParticipantRecord Loser =>
            Outcome.WinnerPlayerIndex == 0
                ? Metadata.PlayerTwo
                : Metadata.PlayerOne;

        public AnalyticsMatchRecord(
            Guid matchId,
            int seed,
            AnalyticsMatchMetadata metadata,
            AnalyticsMatchOutcome outcome,
            AnalyticsParticipantStatistics playerOneStatistics,
            AnalyticsParticipantStatistics playerTwoStatistics)
            : this(
                matchId,
                seed,
                metadata,
                outcome,
                playerOneStatistics,
                playerTwoStatistics,
                AnalyticsCardStatisticsCollection.Empty)
        {
        }

        public AnalyticsMatchRecord(
            Guid matchId,
            int seed,
            AnalyticsMatchMetadata metadata,
            AnalyticsMatchOutcome outcome,
            AnalyticsParticipantStatistics playerOneStatistics,
            AnalyticsParticipantStatistics playerTwoStatistics,
            AnalyticsCardStatisticsCollection cardStatistics)
            : this(
                matchId,
                seed,
                metadata,
                outcome,
                playerOneStatistics,
                playerTwoStatistics,
                cardStatistics,
                AnalyticsEffectStatisticsCollection.Empty,
                AnalyticsReactionStatisticsCollection.Empty)
        {
        }

        public AnalyticsMatchRecord(
            Guid matchId,
            int seed,
            AnalyticsMatchMetadata metadata,
            AnalyticsMatchOutcome outcome,
            AnalyticsParticipantStatistics playerOneStatistics,
            AnalyticsParticipantStatistics playerTwoStatistics,
            AnalyticsCardStatisticsCollection cardStatistics,
            AnalyticsEffectStatisticsCollection effectStatistics,
            AnalyticsReactionStatisticsCollection reactionStatistics)
        {
            if (matchId == Guid.Empty)
                throw new ArgumentException(
                    "Match ID cannot be empty.",
                    nameof(matchId));

            if (metadata == null)
                throw new ArgumentNullException(
                    nameof(metadata));

            if (outcome == null)
                throw new ArgumentNullException(
                    nameof(outcome));

            if (playerOneStatistics == null)
                throw new ArgumentNullException(
                    nameof(playerOneStatistics));

            if (playerTwoStatistics == null)
                throw new ArgumentNullException(
                    nameof(playerTwoStatistics));

            if (cardStatistics == null)
                throw new ArgumentNullException(
                    nameof(cardStatistics));

            if (effectStatistics == null)
                throw new ArgumentNullException(
                    nameof(effectStatistics));

            if (reactionStatistics == null)
                throw new ArgumentNullException(
                    nameof(reactionStatistics));

            if (playerOneStatistics.PlayerIndex !=
                metadata.PlayerOne.PlayerIndex)
            {
                throw new ArgumentException(
                    "Player one statistics do not match participant.",
                    nameof(playerOneStatistics));
            }

            if (playerTwoStatistics.PlayerIndex !=
                metadata.PlayerTwo.PlayerIndex)
            {
                throw new ArgumentException(
                    "Player two statistics do not match participant.",
                    nameof(playerTwoStatistics));
            }

            if (outcome.CompletedAtUtc < metadata.StartedAtUtc)
            {
                throw new ArgumentException(
                    "Match completion cannot precede match start.",
                    nameof(outcome));
            }

            SchemaVersion = CurrentSchemaVersion;
            MatchId = matchId;
            Seed = seed;

            Metadata = metadata;
            Outcome = outcome;

            PlayerOneStatistics = playerOneStatistics;
            PlayerTwoStatistics = playerTwoStatistics;

            CardStatistics = cardStatistics;
            EffectStatistics = effectStatistics;
            ReactionStatistics = reactionStatistics;
        }

        public AnalyticsParticipantRecord GetParticipant(
            int playerIndex)
        {
            switch (playerIndex)
            {
                case 0:
                    return Metadata.PlayerOne;

                case 1:
                    return Metadata.PlayerTwo;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(playerIndex));
            }
        }

        public AnalyticsParticipantStatistics GetStatistics(
            int playerIndex)
        {
            switch (playerIndex)
            {
                case 0:
                    return PlayerOneStatistics;

                case 1:
                    return PlayerTwoStatistics;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(playerIndex));
            }
        }

        public bool IsWinner(int playerIndex)
        {
            if (playerIndex < 0 || playerIndex > 1)
                throw new ArgumentOutOfRangeException(
                    nameof(playerIndex));

            return Outcome.WinnerPlayerIndex == playerIndex;
        }
    }
}