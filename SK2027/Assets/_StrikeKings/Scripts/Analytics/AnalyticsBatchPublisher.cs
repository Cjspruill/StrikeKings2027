using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public enum AnalyticsBatchPublicationStatus
    {
        Published, AlreadyPublished, Disabled, DevelopmentUnavailable,
        DeferredDuringGameplayPublication, InvalidSnapshot, BatchNotTerminal,
        CaptureRejected, ReportRejected, IdentityConflict, StorageUnavailable
    }

    public sealed class AnalyticsBatchPublicationResult
    {
        public AnalyticsBatchPublicationStatus Status { get; }
        public Guid BatchId { get; }
        public string PublishedDirectory { get; }
        public int StoredCaptureCount { get; }
        public int BalanceEligibleCount { get; }
        public int? RejectedMatchIndex { get; }
        public AnalyticsSaveResult? CaptureFailure { get; }
        public AnalyticsExportStatus? ReportFailure { get; }
        public bool IsPublished => Status == AnalyticsBatchPublicationStatus.Published ||
            Status == AnalyticsBatchPublicationStatus.AlreadyPublished;

        internal AnalyticsBatchPublicationResult(AnalyticsBatchPublicationStatus status, Guid id,
            string directory = null, int stored = 0, int eligible = 0, int? index = null,
            AnalyticsSaveResult? captureFailure = null, AnalyticsExportStatus? reportFailure = null)
        {
            Status = status;
            BatchId = id;
            PublishedDirectory = directory;
            StoredCaptureCount = stored;
            BalanceEligibleCount = eligible;
            RejectedMatchIndex = index;
            CaptureFailure = captureFailure;
            ReportFailure = reportFailure;
        }
    }

    // Atomic immutable archive of a terminal experiment. Each archive owns its
    // DA03 store, eliminating unrelated captures from DA04 discovery. No live
    // match references, gameplay callbacks, network, or background execution.
    public sealed class AnalyticsBatchPublisher
    {
        public const int CurrentManifestVersion = 2;
        public const string ManifestFileName = "batch_manifest.json";
        public const string EntriesCsvFileName = "batch_entries.csv";
        public const string CapturesDirectory = "captures";
        public const string RawJsonDirectory = "raw-json";
        public const string RawCsvDirectory = "raw-csv";
        public const string BalanceJsonDirectory = "balance-successful-json";
        public const string BalanceCsvDirectory = "balance-successful-csv";
        public const string WriterLockFileName = ".batch-writer.lock";

        public string RootDirectory { get; }
        public AnalyticsSettings Settings { get; }

        public AnalyticsBatchPublisher(string rootDirectory, AnalyticsSettings settings)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            if (string.IsNullOrWhiteSpace(rootDirectory) || !Path.IsPathRooted(rootDirectory))
                throw new ArgumentException("An absolute batch archive root is required.", nameof(rootDirectory));
            string prefix = Path.GetPathRoot(rootDirectory);
            if (string.IsNullOrEmpty(prefix) ||
                (Path.DirectorySeparatorChar == '\\' && prefix.Length == 1) ||
                (!prefix.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) &&
                 !prefix.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal)))
                throw new ArgumentException("Drive-relative roots are not supported.", nameof(rootDirectory));
            RootDirectory = Path.GetFullPath(rootDirectory);
        }

        // Report generation is separately opt-in. A persistence-only archive
        // remains a valid DA03 store and contains its versioned internal ledger.
        public AnalyticsBatchPublicationResult Publish(AnalyticsBatchExecutionSnapshot snapshot,
            bool includeReports = false)
        {
            Guid id = snapshot?.BatchId ?? Guid.Empty;
            if (GameplayObserverMutationGuard.IsActive)
                return Result(AnalyticsBatchPublicationStatus.DeferredDuringGameplayPublication, id);
            if (!AnalyticsBatchMatchRunner.IsDevelopmentAvailable)
                return Result(AnalyticsBatchPublicationStatus.DevelopmentUnavailable, id);
            if (snapshot == null || id == Guid.Empty || snapshot.Plan == null)
                return Result(AnalyticsBatchPublicationStatus.InvalidSnapshot, id);
            if (!Settings.CanPersistNewMatchRecords ||
                snapshot.CapturePolicy?.CanPersistNewMatchRecords != true ||
                (includeReports && !Settings.CanExportLocalRecords))
                return Result(AnalyticsBatchPublicationStatus.Disabled, id);
            if (!snapshot.IsTerminal || snapshot.PendingCount != 0)
                return Result(AnalyticsBatchPublicationStatus.BatchNotTerminal, id);
            if (!ValidateSnapshot(snapshot))
                return Result(AnalyticsBatchPublicationStatus.InvalidSnapshot, id);

            // A failed serialization/DA03 save/report cannot publish an
            // incomplete archive. A trusted caller can retry the same frozen
            // snapshot; it never changes gameplay or reruns an entry.
            string staging = null;
            bool ownsStaging = false;
            try
            {
                RequireDirectoryChain(RootDirectory);
                Directory.CreateDirectory(RootDirectory);
                RequireDirectoryChain(RootDirectory);
                string lockPath = Path.Combine(RootDirectory, WriterLockFileName);
                RequireRegularFileOrMissing(lockPath);
                using (var writerLock = new FileStream(lockPath, FileMode.OpenOrCreate,
                    FileAccess.ReadWrite, FileShare.None))
                {
                    string destination = Path.Combine(RootDirectory, id.ToString("N"));
                    string existing = null;
                    foreach (string path in Directory.EnumerateFileSystemEntries(RootDirectory))
                    {
                        if (!Guid.TryParse(Path.GetFileName(path), out Guid found) || found != id) continue;
                        if (existing != null) return Result(AnalyticsBatchPublicationStatus.IdentityConflict, id);
                        existing = path;
                    }
                    if (existing != null && (!string.Equals(Path.GetFileName(existing), id.ToString("N"),
                        StringComparison.Ordinal) || !IsRegularDirectory(existing)))
                        return Result(AnalyticsBatchPublicationStatus.IdentityConflict, id);

                    staging = Path.Combine(RootDirectory, "." + id.ToString("N") + "." +
                        Guid.NewGuid().ToString("N") + ".tmp");
                    if (TryAttributes(staging, out _))
                        return Result(AnalyticsBatchPublicationStatus.StorageUnavailable, id);
                    Directory.CreateDirectory(staging);
                    ownsStaging = true;
                    RequireDirectoryChain(staging);
                    string captureRoot = Path.Combine(staging, CapturesDirectory);
                    Directory.CreateDirectory(captureRoot);
                    var storage = new AnalyticsLocalStorage(captureRoot, Settings);
                    var eligible = new List<Guid>();
                    int stored = 0;
                    foreach (var row in snapshot.Entries)
                    {
                        var capture = row.AcceptedCapture;
                        if (capture == null) continue;
                        var saved = storage.Save(capture);
                        if (saved != AnalyticsSaveResult.Saved)
                            return new AnalyticsBatchPublicationResult(AnalyticsBatchPublicationStatus.CaptureRejected,
                                id, index: row.Match.MatchIndex, captureFailure: saved);
                        stored++;
                        if (row.Status == AnalyticsBatchEntryStatus.Succeeded) eligible.Add(capture.MatchId);
                    }

                    if (includeReports)
                    {
                        // Raw export contains every accepted capture. Balance
                        // excludes abnormal runs even if recovery yielded an
                        // authoritative victory. The outer manifest records
                        // exactly which IDs were eligible.
                        var query = AnalyticsRecordQuery.ForMatchIds(eligible);
                        var raw = new AnalyticsExportBuilder(storage);
                        var balance = new AnalyticsBalanceReportBuilder(storage);
                        var folders = new[] { RawJsonDirectory, RawCsvDirectory, BalanceJsonDirectory, BalanceCsvDirectory };
                        for (int i = 0; i < folders.Length; i++)
                        {
                            var format = i % 2 == 0 ? AnalyticsExportFormat.Json : AnalyticsExportFormat.Csv;
                            var report = i < 2 ? raw.Build(format) : balance.Build(format, query);
                            if (report.Status != AnalyticsExportStatus.Success)
                                return new AnalyticsBatchPublicationResult(AnalyticsBatchPublicationStatus.ReportRejected,
                                    id, reportFailure: report.Status);
                            if (report.RecordCount != (i < 2 ? stored : eligible.Count))
                                return new AnalyticsBatchPublicationResult(AnalyticsBatchPublicationStatus.ReportRejected,
                                    id, reportFailure: AnalyticsExportStatus.InvalidStoredRecords);
                            WriteReport(staging, folders[i], report);
                        }
                    }

                    var manifest = Manifest.From(snapshot, includeReports, stored, eligible.Count);
                    WriteManifest(staging, manifest);
                    if (includeReports) WriteEntriesCsv(staging, manifest);
                    if (existing != null)
                    {
                        if (!TreeEquals(staging, existing))
                            return Result(AnalyticsBatchPublicationStatus.IdentityConflict, id);
                        return new AnalyticsBatchPublicationResult(AnalyticsBatchPublicationStatus.AlreadyPublished,
                            id, destination, stored, eligible.Count);
                    }

                    Directory.Move(staging, destination);
                    ownsStaging = false;
                    return new AnalyticsBatchPublicationResult(AnalyticsBatchPublicationStatus.Published,
                        id, destination, stored, eligible.Count);
                }
            }
            catch (Exception error) when (IsStorageError(error))
            {
                return Result(AnalyticsBatchPublicationStatus.StorageUnavailable, id);
            }
            finally
            {
                if (ownsStaging) CleanupStaging(staging);
            }
        }

        private static bool ValidateSnapshot(AnalyticsBatchExecutionSnapshot snapshot)
        {
            if (snapshot.AttemptedCount > snapshot.Plan.MatchCount ||
                (snapshot.Status == AnalyticsBatchExecutionStatus.Completed && snapshot.NotAttemptedCount != 0))
                return false;
            var ids = new HashSet<Guid>();
            for (int i = 0; i < snapshot.Entries.Count; i++)
            {
                var row = snapshot.Entries[i];
                if (row == null || !ReferenceEquals(row.Match, snapshot.Plan.Matches[i]) ||
                    row.Status == AnalyticsBatchEntryStatus.CleanupPending || row.RunResult?.CleanupPending == true)
                    return false;
                var capture = row.AcceptedCapture;
                if (capture != null)
                {
                    if (row.RunResult == null || !ReferenceEquals(row.RunResult.Capture, capture) ||
                        row.RunResult.MatchIndex != i || row.RunResult.Seed != row.Match.Seed ||
                        capture.MatchId == Guid.Empty || capture.Seed != row.Match.Seed || !ids.Add(capture.MatchId) ||
                        (row.Status != AnalyticsBatchEntryStatus.Succeeded && row.Status != AnalyticsBatchEntryStatus.Failed))
                        return false;
                    if (!AnalyticsBatchCoordinator.ValidCapture(snapshot.Plan, row.Match, row.RunResult))
                        return false;
                }
                if (row.Status == AnalyticsBatchEntryStatus.Succeeded &&
                    (row.RunResult?.Success != true || capture?.FinalizedMatch?.IsCompleted != true ||
                     capture.FinalizedMatch.CompletedRecord == null || !capture.HasTerminalEvent ||
                     capture.HasProcessingFault || row.RunResult.FinalMatchStatus != MatchStatus.Completed ||
                     capture.LastFullyProcessedSequence != capture.LastSequenceNumber ||
                     !snapshot.Plan.MatchesStartup(row.Match, capture.StartInfo, capture.Metadata)))
                    return false;
            }
            return ids.Count == snapshot.AcceptedCaptureCount;
        }

        private static AnalyticsBatchPublicationResult Result(AnalyticsBatchPublicationStatus status, Guid id)
            => new AnalyticsBatchPublicationResult(status, id);

        private static void WriteReport(string staging, string folder, AnalyticsExportResult report)
        {
            string path = Path.Combine(staging, folder);
            Directory.CreateDirectory(path);
            foreach (var file in report.Files)
            {
                if (string.IsNullOrEmpty(file.FileName) || file.FileName == "." || file.FileName == ".." ||
                    !string.Equals(file.FileName, Path.GetFileName(file.FileName), StringComparison.Ordinal))
                    throw new IOException("Invalid report basename.");
                using (var stream = new FileStream(Path.Combine(path, file.FileName), FileMode.CreateNew,
                    FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = AnalyticsExportBuilder.Utf8.GetBytes(file.Content);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
            }
        }

        private static void WriteManifest(string path, Manifest manifest)
        {
            var serializer = new DataContractJsonSerializer(typeof(Manifest),
                new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 1000000 });
            using (var stream = new FileStream(Path.Combine(path, ManifestFileName), FileMode.CreateNew,
                FileAccess.Write, FileShare.None))
            {
                serializer.WriteObject(stream, manifest);
                stream.Flush(true);
            }
        }

        private static void WriteEntriesCsv(string path, Manifest manifest)
        {
            using (var stream = new FileStream(Path.Combine(path, EntriesCsvFileName), FileMode.CreateNew,
                FileAccess.Write, FileShare.None))
            {
                using (var writer = new StreamWriter(stream, AnalyticsExportBuilder.Utf8, 4096, true))
                {
                    writer.NewLine = "\r\n";
                    writer.WriteLine("MatchIndex,PairIndex,RepetitionIndex,IsSeatReversed,PlayerOneFighterId,PlayerTwoFighterId," +
                        "Difficulty,Seed,OpeningPlayerIndex,EntryStatus,RunStatus,MatchId,CaptureKind,BalanceEligible," +
                        "TickCount,RecoveryTickCount,AICommandCount,AutomaticStepCount,SyntheticElapsedSeconds,FinalMatchStatus," +
                        "FailureType,CleanupFailureType,CaptureReason,CaptureProcessingFault,LastSequenceNumber,LastFullyProcessedSequence," +
                        "LastHostOutcome,LastAutomaticOutcome,LastCommandOutcome");
                    foreach (var e in manifest.Entries)
                    {
                        object[] values = { e.MatchIndex, e.PairIndex, e.RepetitionIndex, e.IsSeatReversed,
                            e.PlayerOneFighterId, e.PlayerTwoFighterId, e.Difficulty, e.Seed, e.OpeningPlayerIndex,
                            e.EntryStatus, e.RunStatus, e.MatchId, e.CaptureKind, e.BalanceEligible, e.TickCount,
                            e.RecoveryTickCount, e.AICommandCount, e.AutomaticStepCount, e.SyntheticElapsedSeconds,
                            e.FinalMatchStatus, e.FailureType, e.CleanupFailureType, e.CaptureReason,
                            e.CaptureProcessingFault, e.LastSequenceNumber, e.LastFullyProcessedSequence,
                            e.LastHostOutcome, e.LastAutomaticOutcome, e.LastCommandOutcome };
                        writer.WriteLine(string.Join(",", values.Select(CsvCell)));
                    }
                    writer.Flush();
                }
                stream.Flush(true);
            }
        }

        private static string CsvCell(object value)
        {
            if (value == null) return "";
            if (value is bool flag) return flag ? "true" : "false";
            string text = value is double number ? number.ToString("R", CultureInfo.InvariantCulture) :
                Convert.ToString(value, CultureInfo.InvariantCulture);
            if (text.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
                return "\"" + text.Replace("\"", "\"\"") + "\"";
            return text;
        }

        [DataContract]
        private sealed class Manifest
        {
            [DataMember(Order = 1)] public int ManifestVersion;
            [DataMember(Order = 2)] public string BatchId;
            [DataMember(Order = 3)] public int PlanVersion;
            [DataMember(Order = 4)] public int BaseSeed;
            [DataMember(Order = 5)] public string GameVersion;
            [DataMember(Order = 6)] public string RulesVersion;
            [DataMember(Order = 7)] public int RepetitionsPerCell;
            [DataMember(Order = 8)] public string[] FighterIds;
            [DataMember(Order = 9)] public string[] Difficulties;
            [DataMember(Order = 10)] public string Status;
            [DataMember(Order = 11)] public int PlannedCount;
            [DataMember(Order = 12)] public int AttemptedCount;
            [DataMember(Order = 13)] public int NotAttemptedCount;
            [DataMember(Order = 14)] public int SuccessfulCount;
            [DataMember(Order = 15)] public int FailedCount;
            [DataMember(Order = 16)] public bool AllSucceeded;
            [DataMember(Order = 17)] public int StoredCaptureCount;
            [DataMember(Order = 18)] public int CompletedCaptureCount;
            [DataMember(Order = 19)] public int AbortedCaptureCount;
            [DataMember(Order = 20)] public int PartialCaptureCount;
            [DataMember(Order = 21)] public long TotalTicks;
            [DataMember(Order = 22)] public long TotalRecoveryTicks;
            [DataMember(Order = 23)] public bool ReportsIncluded;
            [DataMember(Order = 24)] public int BalanceEligibleCount;
            [DataMember(Order = 25)] public string BalanceScope;
            [DataMember(Order = 26)] public Entry[] Entries;
            [DataMember(Order = 27)] public bool ContinueOnFailure;
            [DataMember(Order = 28)] public int MaximumTicksPerMatch;
            [DataMember(Order = 29)] public int MaximumStallTicks;
            [DataMember(Order = 30)] public double SyntheticTickSeconds;
            [DataMember(Order = 31)] public int MaximumRecoveryTicksPerAttempt;
            [DataMember(Order = 32)] public float ReactionClaimDurationSeconds;
            [DataMember(Order = 33, EmitDefaultValue = false)] public string ContentRevision;

            internal static Manifest From(AnalyticsBatchExecutionSnapshot s, bool reports, int stored, int eligible)
            {
                var p = s.Plan;
                return new Manifest
                {
                    ManifestVersion = CurrentManifestVersion, BatchId = s.BatchId.ToString("N"),
                    PlanVersion = p.PlanVersion, BaseSeed = p.BaseSeed, GameVersion = p.GameVersion,
                    RulesVersion = p.RulesVersion, ContentRevision = p.ContentRevision, RepetitionsPerCell = p.RepetitionsPerCell,
                    FighterIds = p.FighterIds.ToArray(), Difficulties = p.Difficulties.Select(d => d.ToString()).ToArray(),
                    Status = s.Status.ToString(), PlannedCount = p.MatchCount, AttemptedCount = s.AttemptedCount,
                    NotAttemptedCount = s.NotAttemptedCount, SuccessfulCount = s.SuccessfulCount,
                    FailedCount = s.FailedCount, AllSucceeded = s.AllSucceeded, StoredCaptureCount = stored,
                    CompletedCaptureCount = s.CompletedCaptureCount, AbortedCaptureCount = s.AbortedCaptureCount,
                    PartialCaptureCount = s.PartialCaptureCount, TotalTicks = s.TotalTicks,
                    TotalRecoveryTicks = s.TotalRecoveryTicks, ReportsIncluded = reports, BalanceEligibleCount = eligible,
                    BalanceScope = "SuccessfulPlannedRunsOnly", ContinueOnFailure = s.ContinueOnFailure,
                    MaximumTicksPerMatch = s.MaximumTicksPerMatch, MaximumStallTicks = s.MaximumStallTicks,
                    SyntheticTickSeconds = s.SyntheticTickSeconds, MaximumRecoveryTicksPerAttempt = s.MaximumRecoveryTicksPerAttempt,
                    ReactionClaimDurationSeconds = s.ReactionClaimDurationSeconds,
                    Entries = p.Matches.Select(m => Entry.From(m,
                        m.MatchIndex < s.Entries.Count ? s.Entries[m.MatchIndex] : null)).ToArray()
                };
            }
        }

        [DataContract]
        private sealed class Entry
        {
            [DataMember(Order = 1)] public int MatchIndex;
            [DataMember(Order = 2)] public int PairIndex;
            [DataMember(Order = 3)] public int RepetitionIndex;
            [DataMember(Order = 4)] public bool IsSeatReversed;
            [DataMember(Order = 5)] public string PlayerOneFighterId;
            [DataMember(Order = 6)] public string PlayerTwoFighterId;
            [DataMember(Order = 7)] public string Difficulty;
            [DataMember(Order = 8)] public int Seed;
            [DataMember(Order = 9)] public int OpeningPlayerIndex;
            [DataMember(Order = 10)] public string EntryStatus;
            [DataMember(Order = 11)] public string RunStatus;
            [DataMember(Order = 12)] public string MatchId;
            [DataMember(Order = 13)] public string CaptureKind;
            [DataMember(Order = 14)] public bool BalanceEligible;
            [DataMember(Order = 15)] public int? TickCount;
            [DataMember(Order = 16)] public int? RecoveryTickCount;
            [DataMember(Order = 17)] public int? AICommandCount;
            [DataMember(Order = 18)] public int? AutomaticStepCount;
            [DataMember(Order = 19)] public double? SyntheticElapsedSeconds;
            [DataMember(Order = 20)] public string FinalMatchStatus;
            [DataMember(Order = 21)] public string FailureType;
            [DataMember(Order = 22)] public string CleanupFailureType;
            [DataMember(Order = 23)] public string CaptureReason;
            [DataMember(Order = 24)] public bool? CaptureProcessingFault;
            [DataMember(Order = 25)] public long? LastSequenceNumber;
            [DataMember(Order = 26)] public long? LastFullyProcessedSequence;
            [DataMember(Order = 27)] public string LastHostOutcome;
            [DataMember(Order = 28)] public string LastAutomaticOutcome;
            [DataMember(Order = 29)] public string LastCommandOutcome;

            internal static Entry From(AnalyticsBatchMatchPlan p, AnalyticsBatchEntryResult row)
            {
                var r = row?.RunResult;
                var c = row?.AcceptedCapture;
                return new Entry
                {
                    MatchIndex = p.MatchIndex, PairIndex = p.PairIndex, RepetitionIndex = p.RepetitionIndex,
                    IsSeatReversed = p.IsSeatReversed, PlayerOneFighterId = p.PlayerOneFighterId,
                    PlayerTwoFighterId = p.PlayerTwoFighterId, Difficulty = p.Difficulty.ToString(),
                    Seed = p.Seed, OpeningPlayerIndex = p.OpeningPlayerIndex,
                    EntryStatus = row?.Status.ToString() ?? "NotAttempted", RunStatus = r?.Status.ToString(),
                    MatchId = c?.MatchId.ToString("N"), CaptureKind = c == null ? null : AnalyticsStorageCodec.Classify(c).ToString(),
                    BalanceEligible = row?.Status == AnalyticsBatchEntryStatus.Succeeded && c != null,
                    TickCount = r?.TickCount, RecoveryTickCount = r?.RecoveryTickCount, AICommandCount = r?.AICommandCount,
                    AutomaticStepCount = r?.AutomaticStepCount, SyntheticElapsedSeconds = r?.SyntheticElapsedSeconds,
                    FinalMatchStatus = r?.FinalMatchStatus?.ToString(), FailureType = row?.FailureType ?? r?.FailureType,
                    CleanupFailureType = r?.CleanupFailureType, CaptureReason = c?.Reason.ToString(),
                    CaptureProcessingFault = c?.HasProcessingFault, LastSequenceNumber = c?.LastSequenceNumber,
                    LastFullyProcessedSequence = c?.LastFullyProcessedSequence, LastHostOutcome = r?.LastHostOutcome,
                    LastAutomaticOutcome = r?.LastAutomaticOutcome, LastCommandOutcome = r?.LastCommandOutcome
                };
            }
        }

        private static bool TryAttributes(string path, out FileAttributes attributes)
        {
            try { attributes = File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { attributes = default; return false; }
            catch (DirectoryNotFoundException) { attributes = default; return false; }
        }

        private static bool IsRegularDirectory(string path) =>
            TryAttributes(path, out var a) && (a & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory;

        private static void RequireRegularFileOrMissing(string path)
        {
            if (TryAttributes(path, out var a) && (a & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("Invalid writer lock.");
        }

        private static void RequireDirectoryChain(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            string root = Path.GetPathRoot(path);
            string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            path = trimmed.Length < root.Length ? root : trimmed;
            if (TryAttributes(path, out var a) &&
                (a & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("Invalid directory chain.");
            string parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent) && !string.Equals(parent, path, StringComparison.Ordinal))
                RequireDirectoryChain(parent);
        }

        private static bool TreeEquals(string expected, string actual)
        {
            if (!IsRegularDirectory(expected) || !IsRegularDirectory(actual)) return false;
            var names = new HashSet<string>(Directory.EnumerateFileSystemEntries(expected)
                .Select(Path.GetFileName), StringComparer.Ordinal);
            foreach (string target in Directory.EnumerateFileSystemEntries(actual))
            {
                string name = Path.GetFileName(target);
                if (!names.Remove(name)) return false;
                string source = Path.Combine(expected, name);
                if (!TryAttributes(source, out var sa) || !TryAttributes(target, out var ta) ||
                    (sa & FileAttributes.ReparsePoint) != 0 || (ta & FileAttributes.ReparsePoint) != 0)
                    return false;
                bool directory = (sa & FileAttributes.Directory) != 0;
                if (directory != ((ta & FileAttributes.Directory) != 0)) return false;
                if (directory ? !TreeEquals(source, target) : !FilesEqual(source, target)) return false;
            }
            return names.Count == 0;
        }

        private static bool FilesEqual(string left, string right)
        {
            using (var a = new FileStream(left, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var b = new FileStream(right, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (a.Length != b.Length) return false;
                var x = new byte[8192]; var y = new byte[8192];
                int n;
                while ((n = a.Read(x, 0, x.Length)) > 0)
                {
                    int offset = 0;
                    while (offset < n)
                    {
                        int read = b.Read(y, offset, n - offset);
                        if (read == 0) return false;
                        offset += read;
                    }
                    for (int i = 0; i < n; i++) if (x[i] != y[i]) return false;
                }
                return b.ReadByte() == -1;
            }
        }

        private static void CleanupStaging(string path)
        {
            // Only our exclusively created, unpublished directory. Reject
            // linked entries instead of traversing them.
            try
            {
                RequireDirectoryChain(path);
                DeleteTree(path);
            }
            catch (Exception error) when (IsStorageError(error)) { }
        }

        private static void DeleteTree(string path)
        {
            if (!IsRegularDirectory(path)) return;
            foreach (string entry in Directory.EnumerateFileSystemEntries(path))
            {
                if (!TryAttributes(entry, out var a) || (a & FileAttributes.ReparsePoint) != 0) continue;
                if ((a & FileAttributes.Directory) != 0) DeleteTree(entry);
                else File.Delete(entry);
            }
            Directory.Delete(path, false);
        }

        private static bool IsStorageError(Exception e) => e is IOException || e is UnauthorizedAccessException ||
            e is SecurityException || e is ArgumentException || e is NotSupportedException ||
            e is SerializationException || e is InvalidDataContractException || e is InvalidOperationException;
    }
}
