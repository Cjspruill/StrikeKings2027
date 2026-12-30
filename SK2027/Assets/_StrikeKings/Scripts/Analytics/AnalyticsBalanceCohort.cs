using System;
using System.Collections.Generic;

namespace StrikeKings.Analytics
{
    // Exact, ordered-seat comparison key. No inferred version, mode, fighter
    // or controller information. In particular, AI-only runs share the raw
    // PlayerVsAI mode with human-vs-AI, but never share a cohort.
    public sealed class AnalyticsBalanceCohortKey : IEquatable<AnalyticsBalanceCohortKey>
    {
        public int StorageVersion { get; }
        public string GameVersion { get; }
        public string RulesVersion { get; }
        public string ContentRevision { get; }
        public string CardDatabaseRevision { get; }
        public string ContentFingerprint { get; }
        public string InputScheme { get; }
        public double? ReactionClaimDurationSeconds { get; }
        public string MatchMode { get; }
        public bool IsAutomatedPlaytest { get; }
        public int OpeningPlayerIndex { get; }
        public string PlayerOneFighterId { get; }
        public string PlayerTwoFighterId { get; }
        public string PlayerOneControllerType { get; }
        public string PlayerTwoControllerType { get; }
        public string PlayerOneAIDifficulty { get; }
        public string PlayerTwoAIDifficulty { get; }
        public int PlayerOneStartingDurability { get; }
        public int PlayerTwoStartingDurability { get; }

        internal AnalyticsBalanceCohortKey(AnalyticsStoredCapture record)
        {
            var start = record.Capture.StartInfo;
            var metadata = record.Capture.Metadata;
            StorageVersion = record.StorageVersion;
            GameVersion = start.GameVersion;
            RulesVersion = start.RulesVersion;
            ContentRevision = start.ContentRevision;
            CardDatabaseRevision = start.CardDatabaseRevision;
            ContentFingerprint = start.ContentFingerprint;
            InputScheme = start.InputScheme;
            ReactionClaimDurationSeconds = start.ReactionClaimDurationSeconds;
            MatchMode = start.MatchMode;
            IsAutomatedPlaytest = metadata.IsAutomatedPlaytest;
            OpeningPlayerIndex = start.OpeningPlayerIndex;
            PlayerOneFighterId = start.PlayerOneFighterId;
            PlayerTwoFighterId = start.PlayerTwoFighterId;
            PlayerOneControllerType = metadata.PlayerOne.ControllerType;
            PlayerTwoControllerType = metadata.PlayerTwo.ControllerType;
            PlayerOneAIDifficulty = metadata.PlayerOne.AIDifficulty;
            PlayerTwoAIDifficulty = metadata.PlayerTwo.AIDifficulty;
            PlayerOneStartingDurability = start.PlayerOneStartingDurability;
            PlayerTwoStartingDurability = start.PlayerTwoStartingDurability;
        }

        public bool Equals(AnalyticsBalanceCohortKey other) =>
            other != null && StorageVersion == other.StorageVersion &&
            string.Equals(GameVersion, other.GameVersion, StringComparison.Ordinal) &&
            string.Equals(RulesVersion, other.RulesVersion, StringComparison.Ordinal) &&
            string.Equals(ContentRevision, other.ContentRevision, StringComparison.Ordinal) &&
            string.Equals(CardDatabaseRevision, other.CardDatabaseRevision, StringComparison.Ordinal) &&
            string.Equals(ContentFingerprint, other.ContentFingerprint, StringComparison.Ordinal) &&
            string.Equals(InputScheme, other.InputScheme, StringComparison.Ordinal) &&
            ReactionClaimDurationSeconds == other.ReactionClaimDurationSeconds &&
            string.Equals(MatchMode, other.MatchMode, StringComparison.Ordinal) &&
            IsAutomatedPlaytest == other.IsAutomatedPlaytest &&
            OpeningPlayerIndex == other.OpeningPlayerIndex &&
            string.Equals(PlayerOneFighterId, other.PlayerOneFighterId, StringComparison.Ordinal) &&
            string.Equals(PlayerTwoFighterId, other.PlayerTwoFighterId, StringComparison.Ordinal) &&
            string.Equals(PlayerOneControllerType, other.PlayerOneControllerType, StringComparison.Ordinal) &&
            string.Equals(PlayerTwoControllerType, other.PlayerTwoControllerType, StringComparison.Ordinal) &&
            string.Equals(PlayerOneAIDifficulty, other.PlayerOneAIDifficulty, StringComparison.Ordinal) &&
            string.Equals(PlayerTwoAIDifficulty, other.PlayerTwoAIDifficulty, StringComparison.Ordinal) &&
            PlayerOneStartingDurability == other.PlayerOneStartingDurability &&
            PlayerTwoStartingDurability == other.PlayerTwoStartingDurability;

        public override bool Equals(object obj) => Equals(obj as AnalyticsBalanceCohortKey);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StorageVersion;
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(GameVersion);
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(RulesVersion);
                hash = hash * 31 + (ContentRevision == null ? 0 : StringComparer.Ordinal.GetHashCode(ContentRevision));
                hash = hash * 31 + (CardDatabaseRevision == null ? 0 : StringComparer.Ordinal.GetHashCode(CardDatabaseRevision));
                hash = hash * 31 + (ContentFingerprint == null ? 0 : StringComparer.Ordinal.GetHashCode(ContentFingerprint));
                hash = hash * 31 + (InputScheme == null ? 0 : StringComparer.Ordinal.GetHashCode(InputScheme));
                hash = hash * 31 + ReactionClaimDurationSeconds.GetHashCode();
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(MatchMode);
                hash = hash * 31 + IsAutomatedPlaytest.GetHashCode();
                hash = hash * 31 + OpeningPlayerIndex;
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(PlayerOneFighterId);
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(PlayerTwoFighterId);
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(PlayerOneControllerType);
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(PlayerTwoControllerType);
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(PlayerOneAIDifficulty);
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(PlayerTwoAIDifficulty);
                hash = hash * 31 + PlayerOneStartingDurability;
                return hash * 31 + PlayerTwoStartingDurability;
            }
        }
    }

    public enum AnalyticsBalanceExclusionReason
    {
        MissingStartup,
        MissingParticipantMetadata,
        UnspecifiedVersion,
        MissingFighterIdentity,
        UnsupportedParticipantConfiguration,
        ControlledDevelopmentScenario
    }

    public sealed class AnalyticsBalanceExcludedCapture
    {
        public Guid MatchId { get; }
        public AnalyticsStoredCaptureKind Kind { get; }
        public AnalyticsBalanceExclusionReason Reason { get; }

        internal AnalyticsBalanceExcludedCapture(Guid matchId, AnalyticsStoredCaptureKind kind,
            AnalyticsBalanceExclusionReason reason)
        { MatchId = matchId; Kind = kind; Reason = reason; }
    }

    // Match outcomes and per-seat/fighter summaries from one comparable
    // cohort. Outcome and statistics denominators are deliberately separate.
    public sealed class AnalyticsBalanceCohort
    {
        public AnalyticsBalanceCohortKey Key { get; }
        public int CaptureCount => CompletedCount + AbortedCount + PartialCount;
        public int CompletedCount { get; }
        public int AbortedCount { get; }
        public int PartialCount { get; }
        public int CompletedWithFullRecordCount { get; }
        public int CompletedWithoutFullRecordCount => CompletedCount - CompletedWithFullRecordCount;
        public int ProcessingFaultCount { get; }
        public int PlayerOneWins { get; }
        public int PlayerTwoWins { get; }
        public int OpeningSeatWins => Key.OpeningPlayerIndex == 0 ? PlayerOneWins : PlayerTwoWins;
        public int NonOpeningSeatWins => Key.OpeningPlayerIndex == 0 ? PlayerTwoWins : PlayerOneWins;
        public int WinRateDenominator => PlayerOneWins + PlayerTwoWins;
        public double? PlayerOneWinRate => Rate(PlayerOneWins, WinRateDenominator);
        public double? PlayerTwoWinRate => Rate(PlayerTwoWins, WinRateDenominator);
        public double? OpeningSeatWinRate => Rate(OpeningSeatWins, WinRateDenominator);
        public IReadOnlyList<Guid> MatchIds { get; }
        public IReadOnlyList<AnalyticsBalanceParticipantSummary> ParticipantSummaries { get; }
        public IReadOnlyList<AnalyticsBalanceFighterSummary> FighterSummaries { get; }
        public int CardStatisticsSampleCount { get; }
        public int MissingCardStatisticsCount => CompletedCount - CardStatisticsSampleCount;
        public IReadOnlyList<AnalyticsBalanceCardSummary> CardSummaries { get; }
        public int EffectStatisticsSampleCount { get; }
        public int MissingEffectStatisticsCount => CompletedCount - EffectStatisticsSampleCount;
        public int EffectAttributionSampleCount { get; }
        public int InconsistentEffectAttributionCount { get; }
        public int MissingEffectAttributionCount =>
            CompletedCount - EffectAttributionSampleCount - InconsistentEffectAttributionCount;
        public IReadOnlyList<AnalyticsBalanceEffectSummary> EffectSummaries { get; }
        public IReadOnlyList<AnalyticsBalanceEffectAttributionSummary> EffectAttributionSummaries { get; }
        public IReadOnlyList<AnalyticsBalanceReactionSummary> ReactionSummaries { get; }

        // Terminal completed matches only. A missing elapsed measurement is
        // not a zero; adjusted wall clocks are disclosed but not averaged.
        public AnalyticsBalanceMatchMetrics MatchMetrics { get; }
        public IReadOnlyList<AnalyticsBalanceExitReasonSummary> ExitReasons { get; }

        internal AnalyticsBalanceCohort(AnalyticsBalanceCohortKey key, int completed, int aborted,
            int partial, int full, int faults, int firstWins, int secondWins, Guid[] matchIds,
            AnalyticsParticipantBalanceAccumulator first, AnalyticsParticipantBalanceAccumulator second,
            AnalyticsCardBalanceAccumulator cards, AnalyticsEffectBalanceAccumulator effects,
            AnalyticsReactionBalanceAccumulator reactions, AnalyticsMatchBalanceAccumulator match)
        {
            Key = key;
            MatchMetrics = new AnalyticsBalanceMatchMetrics(match);
            ExitReasons = Array.AsReadOnly(match.FreezeReasons());
            CompletedCount = completed;
            AbortedCount = aborted;
            PartialCount = partial;
            CompletedWithFullRecordCount = full;
            ProcessingFaultCount = faults;
            PlayerOneWins = firstWins;
            PlayerTwoWins = secondWins;
            MatchIds = Array.AsReadOnly(matchIds);
            var seatOne = new AnalyticsBalanceParticipantSummary(key, 0, first);
            var seatTwo = new AnalyticsBalanceParticipantSummary(key, 1, second);
            ParticipantSummaries = Array.AsReadOnly(new[] { seatOne, seatTwo });
            FighterSummaries = Array.AsReadOnly(AnalyticsParticipantBalanceAccumulator.FreezeFighters(
                seatOne, seatTwo, first, second));
            CardStatisticsSampleCount = cards.AvailableMatchCount;
            CardSummaries = Array.AsReadOnly(cards.Freeze(key));
            EffectStatisticsSampleCount = effects.AvailableMatchCount;
            EffectAttributionSampleCount = effects.AttributionSampleCount;
            InconsistentEffectAttributionCount = effects.InconsistentAttributionCount;
            EffectSummaries = Array.AsReadOnly(effects.FreezeEffects(key));
            EffectAttributionSummaries = Array.AsReadOnly(effects.FreezeAttributions(key));
            ReactionSummaries = Array.AsReadOnly(reactions.Freeze(key, completed));
        }

        private static double? Rate(int wins, int denominator) =>
            denominator == 0 ? (double?)null : (double)wins / denominator;
    }
}
