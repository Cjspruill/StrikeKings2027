using System;

namespace StrikeKings.Analytics
{
    // Immutable startup evidence. The Phase 11.1 AnalyticsMatchMetadata
    // contract has no match mode/opening seat or identity/seed fields.
    // Preserve its constructor and retain these values separately until
    // final match-record construction is implemented.
    public sealed class AnalyticsMatchStartInfo
    {
        public Guid MatchId { get; }
        public int Seed { get; }
        public string MatchMode { get; }
        public int OpeningPlayerIndex { get; }
        public string GameVersion { get; }
        public string RulesVersion { get; }
        // Null for legacy or explicitly unspecified content provenance.
        public string ContentRevision { get; }
        public string CardDatabaseRevision { get; }
        public string ContentFingerprint { get; }
        public string InputScheme { get; }
        public double? ReactionClaimDurationSeconds { get; }
        public string DevelopmentScenarioId { get; }
        public DateTimeOffset StartedAtUtc { get; }
        public string PlayerOneFighterId { get; }
        public string PlayerTwoFighterId { get; }
        public int PlayerOneStartingDurability { get; }
        public int PlayerTwoStartingDurability { get; }

        internal AnalyticsMatchStartInfo(Guid matchId, int seed,
            string matchMode, int openingPlayerIndex, string gameVersion,
            string rulesVersion, DateTimeOffset startedAtUtc,
            string playerOneFighterId, string playerTwoFighterId,
            int playerOneStartingDurability, int playerTwoStartingDurability,
            string contentRevision = null, string inputScheme = null, double? reactionClaimDurationSeconds = null,
            string developmentScenarioId = null, string cardDatabaseRevision = null, string contentFingerprint = null)
        {
            MatchId = matchId;
            Seed = seed;
            MatchMode = matchMode;
            OpeningPlayerIndex = openingPlayerIndex;
            GameVersion = gameVersion;
            RulesVersion = rulesVersion;
            ContentRevision = ValidateContentRevision(contentRevision);
            if ((cardDatabaseRevision == null) != (contentFingerprint == null) ||
                (contentFingerprint != null && (!AnalyticsContentFingerprint.IsValid(contentFingerprint) ||
                    !AnalyticsContentFingerprint.IsValidRevision(cardDatabaseRevision))))
                throw new ArgumentException("Invalid content fingerprint evidence.", nameof(contentFingerprint));
            CardDatabaseRevision = cardDatabaseRevision;
            ContentFingerprint = contentFingerprint;
            InputScheme = inputScheme;
            ReactionClaimDurationSeconds = reactionClaimDurationSeconds;
            if (developmentScenarioId != null && !StrikeKings.Core.DevelopmentMatchScenario.IsValidScenarioId(developmentScenarioId))
                throw new ArgumentException("Invalid development scenario ID.", nameof(developmentScenarioId));
            DevelopmentScenarioId = developmentScenarioId;
            StartedAtUtc = startedAtUtc.ToUniversalTime();
            PlayerOneFighterId = playerOneFighterId;
            PlayerTwoFighterId = playerTwoFighterId;
            PlayerOneStartingDurability = playerOneStartingDurability;
            PlayerTwoStartingDurability = playerTwoStartingDurability;
        }

        internal static string ValidateContentRevision(string value)
        {
            if (value == null) return null;
            if (string.IsNullOrWhiteSpace(value) || value.Length > 128 || value != value.Trim())
                throw new ArgumentException("Content revision must be a nonblank label of at most 128 characters.", nameof(value));
            return value;
        }
    }
}
