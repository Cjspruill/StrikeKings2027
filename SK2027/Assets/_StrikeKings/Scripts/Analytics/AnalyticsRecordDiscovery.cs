using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public enum AnalyticsRecordDateBasis { StartedAtUtc, CaptureClosedAtUtc }
    public enum AnalyticsDiscoveryIssueKind
    {
        InvalidFileName,
        IdentityConflict,
        InvalidOrUnsupportedRecord,
        StorageUnavailable,
        RecordChangedDuringScan,
        DeferredDuringGameplayPublication
    }

    // Filters are match-level and AND-combined. Fighter and difficulty each
    // match either seat independently; a difficulty requires trusted AI
    // participant metadata. Null filters mean unrestricted.
    public sealed class AnalyticsRecordQuery
    {
        private HashSet<Guid> exactMatchIds;
        public AnalyticsStoredCaptureKind? Kind { get; }
        public string FighterId { get; }
        public string MatchMode { get; }
        public string AIDifficulty { get; }
        public DateTimeOffset? FromInclusiveUtc { get; }
        public DateTimeOffset? ToExclusiveUtc { get; }
        public AnalyticsRecordDateBasis DateBasis { get; }

        public AnalyticsRecordQuery(AnalyticsStoredCaptureKind? kind = null,
            string fighterId = null, string matchMode = null, string aiDifficulty = null,
            DateTimeOffset? fromInclusiveUtc = null, DateTimeOffset? toExclusiveUtc = null,
            AnalyticsRecordDateBasis dateBasis = AnalyticsRecordDateBasis.StartedAtUtc)
        {
            if (kind.HasValue && !Enum.IsDefined(typeof(AnalyticsStoredCaptureKind), kind.Value))
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (!Enum.IsDefined(typeof(AnalyticsRecordDateBasis), dateBasis))
                throw new ArgumentOutOfRangeException(nameof(dateBasis));
            if (fromInclusiveUtc.HasValue && toExclusiveUtc.HasValue &&
                fromInclusiveUtc.Value >= toExclusiveUtc.Value)
                throw new ArgumentException("Date range must be nonempty and increasing.");
            ValidateFilter(fighterId, nameof(fighterId));
            ValidateFilter(matchMode, nameof(matchMode));
            ValidateFilter(aiDifficulty, nameof(aiDifficulty));
            Kind = kind;
            FighterId = fighterId;
            MatchMode = matchMode;
            AIDifficulty = aiDifficulty;
            FromInclusiveUtc = fromInclusiveUtc?.ToUniversalTime();
            ToExclusiveUtc = toExclusiveUtc?.ToUniversalTime();
            DateBasis = dateBasis;
        }

        private static void ValidateFilter(string value, string name)
        {
            if (value != null && string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Use null for an unrestricted filter.", name);
        }

        internal DateTimeOffset? GetDate(AnalyticsStoredCapture record) =>
            DateBasis == AnalyticsRecordDateBasis.CaptureClosedAtUtc
                ? record.Capture.CaptureClosedAtUtc
                : record.Capture.StartInfo?.StartedAtUtc;

        // Batch-only filter. No public caller can change membership after creation.
        // An empty set deliberately matches no records (not an unrestricted query).
        internal static AnalyticsRecordQuery ForMatchIds(IEnumerable<Guid> ids)
        {
            if (ids == null) throw new ArgumentNullException(nameof(ids));
            var query = new AnalyticsRecordQuery();
            query.exactMatchIds = new HashSet<Guid>(ids);
            if (query.exactMatchIds.Contains(Guid.Empty))
                throw new ArgumentException("Empty match identity.", nameof(ids));
            return query;
        }

        internal bool Matches(AnalyticsStoredCapture record)
        {
            if (exactMatchIds != null && !exactMatchIds.Contains(record.Capture.MatchId)) return false;
            if (Kind.HasValue && record.Kind != Kind.Value) return false;
            var start = record.Capture.StartInfo;
            var metadata = record.Capture.Metadata;
            if (FighterId != null && (start == null ||
                (!string.Equals(start.PlayerOneFighterId, FighterId, StringComparison.Ordinal) &&
                 !string.Equals(start.PlayerTwoFighterId, FighterId, StringComparison.Ordinal))))
                return false;
            if (MatchMode != null && (start == null ||
                !string.Equals(start.MatchMode, MatchMode, StringComparison.Ordinal)))
                return false;
            if (AIDifficulty != null && (metadata == null ||
                (!MatchesAI(metadata.PlayerOne) && !MatchesAI(metadata.PlayerTwo))))
                return false;

            var date = GetDate(record);
            if (FromInclusiveUtc.HasValue && (!date.HasValue || date.Value < FromInclusiveUtc.Value))
                return false;
            if (ToExclusiveUtc.HasValue && (!date.HasValue || date.Value >= ToExclusiveUtc.Value))
                return false;
            return true;
        }

        private bool MatchesAI(AnalyticsParticipantRecord participant) =>
            participant != null &&
            string.Equals(participant.ControllerType, "AI", StringComparison.Ordinal) &&
            string.Equals(participant.AIDifficulty, AIDifficulty, StringComparison.Ordinal);
    }

    public sealed class AnalyticsDiscoveryIssue
    {
        public AnalyticsDiscoveryIssueKind Kind { get; }
        public Guid? MatchId { get; }
        public AnalyticsStoredCaptureKind? Category { get; }
        public string FileName { get; }

        internal AnalyticsDiscoveryIssue(AnalyticsDiscoveryIssueKind kind, Guid? matchId,
            AnalyticsStoredCaptureKind? category, string fileName)
        {
            Kind = kind;
            MatchId = matchId;
            Category = category;
            FileName = fileName;
        }
    }

    // Read-only snapshot of validated records and diagnostics. Filtered-out
    // valid records still contribute to ValidRecordCount. Invalid data is
    // never exposed as a successful record, even if excluded by the filter.
    public sealed class AnalyticsDiscoveryReport
    {
        public IReadOnlyList<AnalyticsStoredCapture> Records { get; }
        public IReadOnlyList<AnalyticsDiscoveryIssue> Issues { get; }
        public int CandidateFileCount { get; }
        public int ValidRecordCount { get; }
        public int MatchedRecordCount => Records.Count;
        // False when an I/O failure or concurrent change prevented a complete
        // scan. Data validation issues are separate and remain visible.
        public bool IsComplete { get; }

        internal AnalyticsDiscoveryReport(List<AnalyticsStoredCapture> records,
            List<AnalyticsDiscoveryIssue> issues, int count, int validCount, bool complete)
        {
            Records = records.AsReadOnly();
            Issues = issues.AsReadOnly();
            CandidateFileCount = count;
            ValidRecordCount = validCount;
            IsComplete = complete;
        }
    }

    // DA03 discovery: reuse Phase 11.5.2 Load for actual decoding, identity
    // validation and storage error handling. No new write path or permission.
    // Intentional process-lifetime helpers; no Unity engine dependency.
    // The engine-free analytics assembly cannot reference lifecycle attributes.
#pragma warning disable UAL0010, UAL0013
    public sealed class AnalyticsRecordDiscovery
    {
        private readonly AnalyticsLocalStorage storage;

        private sealed class Candidate
        {
            internal Guid Id;
            internal AnalyticsStoredCaptureKind Category;
            internal string Name;
            internal bool Canonical;
        }

        private static readonly AnalyticsStoredCaptureKind[] Categories =
        {
            AnalyticsStoredCaptureKind.Completed,
            AnalyticsStoredCaptureKind.Aborted,
            AnalyticsStoredCaptureKind.Partial
        };
#pragma warning restore UAL0010, UAL0013

        public AnalyticsRecordDiscovery(AnalyticsLocalStorage storage)
        {
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        public AnalyticsLoadResult Load(Guid matchId, out AnalyticsStoredCapture record) =>
            storage.Load(matchId, out record);

        public AnalyticsDiscoveryReport Discover(AnalyticsRecordQuery query = null)
        {
            query = query ?? new AnalyticsRecordQuery();
            var candidates = new List<Candidate>();
            var issues = new List<AnalyticsDiscoveryIssue>();
            var records = new List<AnalyticsStoredCapture>();
            if (GameplayObserverMutationGuard.IsActive)
            {
                issues.Add(new AnalyticsDiscoveryIssue(
                    AnalyticsDiscoveryIssueKind.DeferredDuringGameplayPublication, null, null, null));
                return new AnalyticsDiscoveryReport(records, issues, 0, 0, false);
            }
            bool complete = true;
            int candidateCount = 0;
            int validCount = 0;

            try
            {
                if (!RegularDirectoryExists(storage.RootDirectory))
                    return new AnalyticsDiscoveryReport(records, issues, 0, 0, true);
            }
            catch (Exception e) when (IsStorageError(e))
            {
                issues.Add(new AnalyticsDiscoveryIssue(AnalyticsDiscoveryIssueKind.StorageUnavailable,
                    null, null, null));
                return new AnalyticsDiscoveryReport(records, issues, 0, 0, false);
            }

            foreach (var category in Categories)
            {
                string folder = Path.Combine(storage.RootDirectory, DirectoryName(category));
                try
                {
                    if (!RegularDirectoryExists(folder)) continue;
                    // Top-level only; no recursive traversal, temp files,
                    // lock files, or unrecognized category directories.
                    foreach (string path in Directory.GetFileSystemEntries(folder))
                    {
                        string name = Path.GetFileName(path);
                        if (!string.Equals(Path.GetExtension(name), ".json", StringComparison.OrdinalIgnoreCase))
                            continue;
                        candidateCount++;
                        string stem = Path.GetFileNameWithoutExtension(name);
                        if (!Guid.TryParse(stem, out Guid id) || id == Guid.Empty)
                        {
                            issues.Add(new AnalyticsDiscoveryIssue(AnalyticsDiscoveryIssueKind.InvalidFileName,
                                null, category, name));
                            continue;
                        }

                        bool canonical = string.Equals(name, id.ToString("N") + ".json", StringComparison.Ordinal);
                        if (!canonical)
                            issues.Add(new AnalyticsDiscoveryIssue(AnalyticsDiscoveryIssueKind.InvalidFileName,
                                id, category, name));
                        // Even parseable noncanonical aliases participate in
                        // conflict detection; none may be returned as records.
                        candidates.Add(new Candidate { Id = id, Category = category, Name = name, Canonical = canonical });
                    }
                }
                catch (Exception e) when (IsStorageError(e))
                {
                    complete = false;
                    issues.Add(new AnalyticsDiscoveryIssue(AnalyticsDiscoveryIssueKind.StorageUnavailable,
                        null, category, null));
                }
            }

            // Scan every category before filtering: duplicates cannot hide in
            // a category the caller did not request.
            foreach (var group in candidates.GroupBy(x => x.Id))
            {
                var entries = group.ToArray();
                if (entries.Length != 1)
                {
                    issues.Add(new AnalyticsDiscoveryIssue(AnalyticsDiscoveryIssueKind.IdentityConflict,
                        group.Key, null, null));
                    continue;
                }

                var candidate = entries[0];
                if (!candidate.Canonical) continue;
                var result = storage.LoadCanonicalAfterDiscovery(candidate.Id, out var record);
                if (result == AnalyticsLoadResult.Loaded && record != null && record.Kind == candidate.Category)
                {
                    validCount++;
                    if (query.Matches(record)) records.Add(record);
                    continue;
                }
                AnalyticsDiscoveryIssueKind issue;
                switch (result)
                {
                    case AnalyticsLoadResult.IdentityConflict:
                        issue = AnalyticsDiscoveryIssueKind.IdentityConflict;
                        break;
                    case AnalyticsLoadResult.InvalidRecord:
                    case AnalyticsLoadResult.InvalidIdentity:
                        issue = AnalyticsDiscoveryIssueKind.InvalidOrUnsupportedRecord;
                        break;
                    case AnalyticsLoadResult.DeferredDuringGameplayPublication:
                        issue = AnalyticsDiscoveryIssueKind.DeferredDuringGameplayPublication;
                        complete = false;
                        break;
                    case AnalyticsLoadResult.StorageUnavailable:
                        issue = AnalyticsDiscoveryIssueKind.StorageUnavailable;
                        complete = false;
                        break;
                    default:
                        issue = AnalyticsDiscoveryIssueKind.RecordChangedDuringScan;
                        complete = false;
                        break;
                }
                issues.Add(new AnalyticsDiscoveryIssue(issue, candidate.Id, candidate.Category, candidate.Name));
            }

            // Descending selected date, unknown dates last, then ordinal
            // canonical ID. Never use filesystem enumeration or timestamps
            // as analytical ordering evidence.
            records.Sort((a, b) =>
            {
                var aDate = query.GetDate(a);
                var bDate = query.GetDate(b);
                int byDate = Nullable.Compare(bDate, aDate);
                return byDate != 0 ? byDate : string.CompareOrdinal(a.MatchId.ToString("N"), b.MatchId.ToString("N"));
            });
            issues.Sort((a, b) =>
            {
                int byId = string.CompareOrdinal(a.MatchId?.ToString("N"), b.MatchId?.ToString("N"));
                if (byId != 0) return byId;
                int byCategory = Nullable.Compare(a.Category, b.Category);
                if (byCategory != 0) return byCategory;
                int byFile = string.CompareOrdinal(a.FileName, b.FileName);
                return byFile != 0 ? byFile : a.Kind.CompareTo(b.Kind);
            });
            return new AnalyticsDiscoveryReport(records, issues, candidateCount, validCount, complete);
        }

        private static string DirectoryName(AnalyticsStoredCaptureKind category)
        {
            switch (category)
            {
                case AnalyticsStoredCaptureKind.Completed: return AnalyticsLocalStorage.CompletedDirectory;
                case AnalyticsStoredCaptureKind.Aborted: return AnalyticsLocalStorage.AbortedDirectory;
                case AnalyticsStoredCaptureKind.Partial: return AnalyticsLocalStorage.PartialDirectory;
                default: throw new ArgumentOutOfRangeException(nameof(category));
            }
        }

        private static bool RegularDirectoryExists(string path)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            if ((attributes & FileAttributes.Directory) == 0 ||
                (attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Analytics path is not a regular directory.");
            return true;
        }

        private static bool IsStorageError(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is SecurityException ||
            e is ArgumentException || e is NotSupportedException;
    }
}
