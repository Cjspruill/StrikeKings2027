using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public enum AnalyticsBalanceAnalysisStatus
    {
        Success,
        Disabled,
        DeferredDuringGameplayPublication,
        DiscoveryIncomplete,
        InvalidStoredRecords,
        PayloadTooLarge
    }

    public sealed class AnalyticsBalanceAnalysisResult
    {
        public AnalyticsBalanceAnalysisStatus Status { get; }
        public int AnalysisVersion => AnalyticsBalanceAnalyzer.CurrentAnalysisVersion;
        public int CandidateFileCount { get; }
        public int ValidRecordCount { get; }
        public int MatchedRecordCount { get; }
        public int CompletedCaptureCount { get; }
        public int AbortedCaptureCount { get; }
        public int PartialCaptureCount { get; }
        public int GroupedCaptureCount { get; }
        public int ExcludedCaptureCount => ExcludedCaptures.Count;
        public bool SkippedInvalidRecords => Status == AnalyticsBalanceAnalysisStatus.Success && Issues.Count != 0;
        public IReadOnlyList<AnalyticsBalanceCohort> Cohorts { get; }
        public IReadOnlyList<AnalyticsBalanceExcludedCapture> ExcludedCaptures { get; }
        public IReadOnlyList<AnalyticsDiscoveryIssue> Issues { get; }

        internal AnalyticsBalanceAnalysisResult(AnalyticsBalanceAnalysisStatus status,
            AnalyticsDiscoveryReport report = null, AnalyticsBalanceCohort[] cohorts = null,
            AnalyticsBalanceExcludedCapture[] excluded = null)
        {
            Status = status;
            CandidateFileCount = report?.CandidateFileCount ?? 0;
            ValidRecordCount = report?.ValidRecordCount ?? 0;
            MatchedRecordCount = report?.MatchedRecordCount ?? 0;
            Issues = Array.AsReadOnly(report?.Issues.ToArray() ?? Array.Empty<AnalyticsDiscoveryIssue>());
            Cohorts = Array.AsReadOnly(cohorts ?? Array.Empty<AnalyticsBalanceCohort>());
            ExcludedCaptures = Array.AsReadOnly(excluded ?? Array.Empty<AnalyticsBalanceExcludedCapture>());
            // Failed scans disclose inventory/diagnostics, never partial
            // analytical counts or computed win rates.
            if (status != AnalyticsBalanceAnalysisStatus.Success) return;
            GroupedCaptureCount = Cohorts.Sum(x => x.CaptureCount);
            CompletedCaptureCount = Cohorts.Sum(x => x.CompletedCount) +
                ExcludedCaptures.Count(x => x.Kind == AnalyticsStoredCaptureKind.Completed);
            AbortedCaptureCount = Cohorts.Sum(x => x.AbortedCount) +
                ExcludedCaptures.Count(x => x.Kind == AnalyticsStoredCaptureKind.Aborted);
            PartialCaptureCount = Cohorts.Sum(x => x.PartialCount) +
                ExcludedCaptures.Count(x => x.Kind == AnalyticsStoredCaptureKind.Partial);
        }
    }

    // DA04: read-only local reporting, independent of new collection.
    // The only existing reporting authorization is local export permission.
    // Never attach to a match, issue a command, modify stats, or rebalance.
    public sealed class AnalyticsBalanceAnalyzer
    {
        public const int CurrentAnalysisVersion = 2;
        private readonly AnalyticsLocalStorage storage;

        public AnalyticsBalanceAnalyzer(AnalyticsLocalStorage storage)
        { this.storage = storage ?? throw new ArgumentNullException(nameof(storage)); }

        public AnalyticsBalanceAnalysisResult Analyze(AnalyticsRecordQuery query = null,
            bool skipInvalidRecords = false) =>
            Analyze(query, skipInvalidRecords, int.MaxValue);

        // Same discovery snapshot and diagnostic precedence for bounded reports.
        internal AnalyticsBalanceAnalysisResult Analyze(AnalyticsRecordQuery query,
            bool skipInvalidRecords, int maximumMatchedRecords)
        {
            if (maximumMatchedRecords < 0)
                throw new ArgumentOutOfRangeException(nameof(maximumMatchedRecords));
            if (GameplayObserverMutationGuard.IsActive)
                return new AnalyticsBalanceAnalysisResult(AnalyticsBalanceAnalysisStatus.DeferredDuringGameplayPublication);
            if (!storage.Settings.CanExportLocalRecords)
                return new AnalyticsBalanceAnalysisResult(AnalyticsBalanceAnalysisStatus.Disabled);

            var report = new AnalyticsRecordDiscovery(storage).Discover(query);
            if (!report.IsComplete)
                return new AnalyticsBalanceAnalysisResult(AnalyticsBalanceAnalysisStatus.DiscoveryIncomplete, report);
            if (report.Issues.Count != 0 && !skipInvalidRecords)
                return new AnalyticsBalanceAnalysisResult(AnalyticsBalanceAnalysisStatus.InvalidStoredRecords, report);

            if (report.MatchedRecordCount > maximumMatchedRecords)
                return new AnalyticsBalanceAnalysisResult(AnalyticsBalanceAnalysisStatus.PayloadTooLarge, report);

            var buckets = new Dictionary<AnalyticsBalanceCohortKey, Accumulator>();
            var excluded = new List<AnalyticsBalanceExcludedCapture>();
            foreach (var record in report.Records)
            {
                if (!TryKey(record, out var key, out var reason))
                {
                    excluded.Add(new AnalyticsBalanceExcludedCapture(record.MatchId, record.Kind, reason));
                    continue;
                }
                if (!buckets.TryGetValue(key, out var bucket))
                {
                    bucket = new Accumulator(key);
                    buckets.Add(key, bucket);
                }
                bucket.Add(record);
            }

            // Stable, culture-independent ordering; no date or filesystem
            // traversal order or randomized string hash affects output.
            var cohorts = buckets.Values.Select(x => x.Freeze())
                .OrderBy(x => x.Key.StorageVersion)
                .ThenBy(x => x.Key.GameVersion, StringComparer.Ordinal)
                .ThenBy(x => x.Key.RulesVersion, StringComparer.Ordinal)
                .ThenBy(x => x.Key.ContentRevision, StringComparer.Ordinal)
                .ThenBy(x => x.Key.CardDatabaseRevision, StringComparer.Ordinal)
                .ThenBy(x => x.Key.ContentFingerprint, StringComparer.Ordinal)
                .ThenBy(x => x.Key.InputScheme, StringComparer.Ordinal)
                .ThenBy(x => x.Key.ReactionClaimDurationSeconds)
                .ThenBy(x => x.Key.MatchMode, StringComparer.Ordinal)
                .ThenBy(x => x.Key.IsAutomatedPlaytest)
                .ThenBy(x => x.Key.PlayerOneFighterId, StringComparer.Ordinal)
                .ThenBy(x => x.Key.PlayerTwoFighterId, StringComparer.Ordinal)
                .ThenBy(x => x.Key.OpeningPlayerIndex)
                .ThenBy(x => x.Key.PlayerOneControllerType, StringComparer.Ordinal)
                .ThenBy(x => x.Key.PlayerTwoControllerType, StringComparer.Ordinal)
                .ThenBy(x => x.Key.PlayerOneAIDifficulty, StringComparer.Ordinal)
                .ThenBy(x => x.Key.PlayerTwoAIDifficulty, StringComparer.Ordinal)
                .ThenBy(x => x.Key.PlayerOneStartingDurability)
                .ThenBy(x => x.Key.PlayerTwoStartingDurability)
                .ToArray();

            return new AnalyticsBalanceAnalysisResult(AnalyticsBalanceAnalysisStatus.Success, report,
                cohorts, excluded.OrderBy(x => x.MatchId.ToString("N"), StringComparer.Ordinal).ToArray());
        }

        private static bool TryKey(AnalyticsStoredCapture record, out AnalyticsBalanceCohortKey key,
            out AnalyticsBalanceExclusionReason reason)
        {
            key = null;
            var start = record.Capture.StartInfo;
            var metadata = record.Capture.Metadata;
            reason = AnalyticsBalanceExclusionReason.MissingStartup;
            if (start == null) return false;
            // Hand-controlled matches are not a representative random sample,
            // even if their remaining settings match a normal cohort.
            reason = AnalyticsBalanceExclusionReason.ControlledDevelopmentScenario;
            if (start.DevelopmentScenarioId != null) return false;
            reason = AnalyticsBalanceExclusionReason.MissingParticipantMetadata;
            if (metadata == null || metadata.PlayerOne == null || metadata.PlayerTwo == null) return false;
            reason = AnalyticsBalanceExclusionReason.UnspecifiedVersion;
            if (!KnownVersion(start.GameVersion) || !KnownVersion(start.RulesVersion)) return false;
            reason = AnalyticsBalanceExclusionReason.MissingFighterIdentity;
            if (!KnownFighter(start.PlayerOneFighterId) || !KnownFighter(start.PlayerTwoFighterId)) return false;

            reason = AnalyticsBalanceExclusionReason.UnsupportedParticipantConfiguration;
            if (start.OpeningPlayerIndex < 0 || start.OpeningPlayerIndex > 1 ||
                start.PlayerOneStartingDurability <= 0 || start.PlayerTwoStartingDurability <= 0 ||
                !ValidParticipant(metadata.PlayerOne) || !ValidParticipant(metadata.PlayerTwo))
                return false;
            bool firstAI = metadata.PlayerOne.ControllerType == "AI";
            bool secondAI = metadata.PlayerTwo.ControllerType == "AI";
            if (start.MatchMode == MatchMode.LocalPlayerVsPlayer.ToString())
            {
                if (metadata.IsAutomatedPlaytest || firstAI || secondAI) return false;
            }
            else if (start.MatchMode == MatchMode.PlayerVsAI.ToString())
            {
                if (metadata.IsAutomatedPlaytest ? !(firstAI && secondAI) : firstAI == secondAI) return false;
            }
            else return false;

            key = new AnalyticsBalanceCohortKey(record);
            return true;
        }

        private static bool KnownVersion(string value) => !string.IsNullOrWhiteSpace(value) &&
            !string.Equals(value.Trim(), AnalyticsRecorder.UnspecifiedVersion, StringComparison.OrdinalIgnoreCase);

        private static bool KnownFighter(string value) => !string.IsNullOrWhiteSpace(value) &&
            !string.Equals(value, "__missing_fighter_id__", StringComparison.Ordinal);

        private static bool ValidParticipant(AnalyticsParticipantRecord participant)
        {
            if (participant.ControllerType == "Human")
                return participant.AIDifficulty == string.Empty;
            if (participant.ControllerType != "AI") return false;
            return participant.AIDifficulty == AIDifficulty.Easy.ToString() ||
                participant.AIDifficulty == AIDifficulty.Medium.ToString() ||
                participant.AIDifficulty == AIDifficulty.Hard.ToString();
        }

        private sealed class Accumulator
        {
            private readonly AnalyticsBalanceCohortKey key;
            private readonly List<Guid> matchIds = new List<Guid>();
            private int completed, aborted, partial, full, faults, firstWins, secondWins;
            private readonly AnalyticsMatchBalanceAccumulator match = new AnalyticsMatchBalanceAccumulator();
            private readonly AnalyticsParticipantBalanceAccumulator first = new AnalyticsParticipantBalanceAccumulator();
            private readonly AnalyticsParticipantBalanceAccumulator second = new AnalyticsParticipantBalanceAccumulator();
            private readonly AnalyticsCardBalanceAccumulator cards = new AnalyticsCardBalanceAccumulator();
            private readonly AnalyticsEffectBalanceAccumulator effects = new AnalyticsEffectBalanceAccumulator();
            private readonly AnalyticsReactionBalanceAccumulator reactions = new AnalyticsReactionBalanceAccumulator();

            internal Accumulator(AnalyticsBalanceCohortKey key) { this.key = key; }

            internal void Add(AnalyticsStoredCapture record)
            {
                matchIds.Add(record.MatchId);
                match.Add(record);
                first.Add(record, 0);
                second.Add(record, 1);
                cards.Add(record);
                effects.Add(record);
                reactions.Add(record);
                if (record.Capture.HasProcessingFault) faults++;
                switch (record.Kind)
                {
                    case AnalyticsStoredCaptureKind.Completed:
                        completed++;
                        if (record.CompletedRecord != null) full++;
                        // DA03 validates the terminal winner and sequence.
                        // A missing legacy stats record does not erase an
                        // authoritative win. Never use an aborted/partial
                        // snapshot or assume a missing winner is a loss.
                        int? winner = record.Capture.FinalizedMatch?.WinnerPlayerIndex;
                        if (winner == 0) firstWins++;
                        else if (winner == 1) secondWins++;
                        break;
                    case AnalyticsStoredCaptureKind.Aborted: aborted++; break;
                    case AnalyticsStoredCaptureKind.Partial: partial++; break;
                }
            }

            internal AnalyticsBalanceCohort Freeze() =>
                new AnalyticsBalanceCohort(key, completed, aborted, partial, full, faults, firstWins,
                    secondWins, matchIds.OrderBy(x => x.ToString("N"), StringComparer.Ordinal).ToArray(),
                    first, second, cards, effects, reactions, match);
        }
    }
}
