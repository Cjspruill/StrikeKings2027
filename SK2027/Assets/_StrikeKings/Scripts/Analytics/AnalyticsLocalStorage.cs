using System;
using System.IO;
using System.Security;
using System.Text;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public enum AnalyticsSaveResult
    {
        Saved,
        AlreadyStored,
        Disabled,
        InvalidCapture,
        IdentityConflict,
        InvalidExistingRecord,
        StorageUnavailable,
        CaptureNotClosed,
        DeferredDuringGameplayPublication
    }

    public enum AnalyticsLoadResult
    {
        Loaded,
        NotFound,
        InvalidIdentity,
        IdentityConflict,
        InvalidRecord,
        StorageUnavailable,
        DeferredDuringGameplayPublication
    }

    // DA03: explicit, synchronous local persistence. The trusted host supplies
    // a dedicated absolute storage root and calls Save only after capture
    // closure. Never attach this object as a gameplay observer.
    // Intentional process-lifetime helpers; no Unity engine dependency.
    // The engine-free analytics assembly cannot reference lifecycle attributes.
#pragma warning disable UAL0010, UAL0013
    public sealed partial class AnalyticsLocalStorage
    {
        public const string CompletedDirectory = "completed";
        public const string AbortedDirectory = "aborted";
        public const string PartialDirectory = "partial";

        // A persistent, empty lock file coordinates cooperating processes.
        // It is deliberately not deleted, which avoids split-lock races.
        public const string WriterLockFileName = ".writer.lock";

        private static readonly object ProcessWriterGate = new object();
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly AnalyticsStoredCaptureKind[] Kinds =
        {
            AnalyticsStoredCaptureKind.Completed,
            AnalyticsStoredCaptureKind.Aborted,
            AnalyticsStoredCaptureKind.Partial
        };
#pragma warning restore UAL0010, UAL0013

        public string RootDirectory { get; }
        public AnalyticsSettings Settings { get; }

        // Construction does not touch the filesystem, including when disabled.
        public AnalyticsLocalStorage(string rootDirectory, AnalyticsSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (string.IsNullOrWhiteSpace(rootDirectory) || !Path.IsPathRooted(rootDirectory))
                throw new ArgumentException("An absolute analytics root is required.", nameof(rootDirectory));
            string rootPrefix = Path.GetPathRoot(rootDirectory);
            if (string.IsNullOrEmpty(rootPrefix) ||
                (Path.DirectorySeparatorChar == '\\' && rootPrefix.Length == 1) ||
                (!rootPrefix.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) &&
                 !rootPrefix.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal)))
                throw new ArgumentException("Drive-relative analytics roots are not supported.", nameof(rootDirectory));

            RootDirectory = Path.GetFullPath(rootDirectory);
            Settings = settings;
        }

        // Trusted host integration: requires permission from BOTH the
        // recorder's original capture settings and this persistence target.
        // It never closes a live recorder, detaches it, or observes gameplay.
        // A disposed recorder can still supply its immutable frozen closure.
        public AnalyticsSaveResult SaveRecorderCapture(AnalyticsRecorder recorder)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return AnalyticsSaveResult.DeferredDuringGameplayPublication;
            if (recorder == null) return AnalyticsSaveResult.InvalidCapture;
            if (!Settings.CanPersistNewMatchRecords || !recorder.Settings.CanPersistNewMatchRecords)
                return AnalyticsSaveResult.Disabled;
            var capture = recorder.CaptureClosure;
            if (capture == null) return AnalyticsSaveResult.CaptureNotClosed;
            return Save(capture);
        }

        // First valid capture per identity wins. Exact duplicate is a no-op;
        // differing payload or category is a conflict, never an overwrite.
        public AnalyticsSaveResult Save(AnalyticsCaptureClosure capture)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return AnalyticsSaveResult.DeferredDuringGameplayPublication;
            if (!Settings.CanPersistNewMatchRecords)
                return AnalyticsSaveResult.Disabled;
            if (capture == null || capture.MatchId == Guid.Empty ||
                !AnalyticsStorageCodec.TrySerialize(Settings, capture, out string json))
                return AnalyticsSaveResult.InvalidCapture;

            // Serialization is independent of the filesystem and completed
            // before any directories, locks or temporary files are created.
            byte[] bytes = Utf8.GetBytes(json);
            var kind = AnalyticsStorageCodec.Classify(capture);
            lock (ProcessWriterGate)
            {
                try
                {
                    EnsureDirectory(RootDirectory);
                    string lockPath = Path.Combine(RootDirectory, WriterLockFileName);
                    RequireRegularFileOrMissing(lockPath);

                    using (var writerLock = new FileStream(lockPath, FileMode.OpenOrCreate,
                        FileAccess.ReadWrite, FileShare.None))
                    {
                        var found = FindAndRead(capture.MatchId, out var existing, out var existingJson);
                        if (found == AnalyticsLoadResult.Loaded)
                            return existing.Kind == kind && string.Equals(existingJson, json, StringComparison.Ordinal)
                                ? AnalyticsSaveResult.AlreadyStored : AnalyticsSaveResult.IdentityConflict;
                        if (found == AnalyticsLoadResult.IdentityConflict)
                            return AnalyticsSaveResult.IdentityConflict;
                        if (found == AnalyticsLoadResult.InvalidRecord)
                            return AnalyticsSaveResult.InvalidExistingRecord;
                        if (found != AnalyticsLoadResult.NotFound)
                            return AnalyticsSaveResult.StorageUnavailable;

                        string folder = CategoryPath(kind);
                        EnsureDirectory(folder);
                        string destination = RecordPath(kind, capture.MatchId);
                        string temporary = Path.Combine(folder, "." + capture.MatchId.ToString("N") +
                            "." + Guid.NewGuid().ToString("N") + ".tmp");

                        bool ownsTemporary = false;
                        try
                        {
                            using (var stream = new FileStream(temporary, FileMode.CreateNew,
                                FileAccess.Write, FileShare.None))
                            {
                                ownsTemporary = true;
                                stream.Write(bytes, 0, bytes.Length);
                                stream.Flush(true);
                            }
                            // Same-directory rename publishes a complete record.
                            // File.Move with two arguments never overwrites.
                            File.Move(temporary, destination);
                            ownsTemporary = false;
                            return AnalyticsSaveResult.Saved;
                        }
                        finally
                        {
                            if (ownsTemporary)
                            {
                                try { File.Delete(temporary); }
                                catch (Exception e) when (IsStorageError(e)) { }
                            }
                        }
                    }
                }
                catch (Exception e) when (IsStorageError(e))
                {
                    return AnalyticsSaveResult.StorageUnavailable;
                }
            }
        }

        // Reading prior local captures never requires collection/persistence
        // permission and never creates directories or acquires a writer lock.
        // This is retrieval, not authorization to export.
        public AnalyticsLoadResult Load(Guid matchId, out AnalyticsStoredCapture document) =>
            LoadInternal(matchId, true, out document);

        // Discovery already scanned every identity candidate (including
        // aliases), so do not rescan every directory for every record.
        internal AnalyticsLoadResult LoadCanonicalAfterDiscovery(Guid matchId, out AnalyticsStoredCapture document) =>
            LoadInternal(matchId, false, out document);

        private AnalyticsLoadResult LoadInternal(Guid matchId, bool scanAliases,
            out AnalyticsStoredCapture document)
        {
            document = null;
            if (GameplayObserverMutationGuard.IsActive)
                return AnalyticsLoadResult.DeferredDuringGameplayPublication;
            if (matchId == Guid.Empty) return AnalyticsLoadResult.InvalidIdentity;
            try
            {
                return FindAndRead(matchId, out document, out _, scanAliases);
            }
            catch (Exception e) when (IsStorageError(e))
            {
                document = null;
                return AnalyticsLoadResult.StorageUnavailable;
            }
        }

        private AnalyticsLoadResult FindAndRead(Guid matchId, out AnalyticsStoredCapture document,
            out string json, bool scanAliases = true)
        {
            document = null;
            json = null;
            if (!DirectoryPresent(RootDirectory)) return AnalyticsLoadResult.NotFound;

            string discoveredPath = null;
            AnalyticsStoredCaptureKind discoveredKind = default;
            foreach (var kind in Kinds)
            {
                string folder = CategoryPath(kind);
                if (!DirectoryPresent(folder)) continue;
                if (scanAliases)
                {
                    // Match the discovery inventory's interpretation of
                    // parseable GUID aliases, including D-format/case variants.
                    // Never let a malformed alias conceal or duplicate an ID.
                    foreach (string path in Directory.EnumerateFileSystemEntries(folder))
                    {
                        string name = Path.GetFileName(path);
                        if (!string.Equals(Path.GetExtension(name), ".json", StringComparison.OrdinalIgnoreCase) ||
                            !Guid.TryParse(Path.GetFileNameWithoutExtension(name), out Guid id) || id != matchId)
                            continue;
                        if (discoveredPath != null) return AnalyticsLoadResult.IdentityConflict;
                        discoveredPath = path;
                        discoveredKind = kind;
                    }
                }
                else
                {
                    string path = RecordPath(kind, matchId);
                    if (!TryAttributes(path, out _)) continue;
                    if (discoveredPath != null) return AnalyticsLoadResult.IdentityConflict;
                    discoveredPath = path;
                    discoveredKind = kind;
                }
            }

            if (discoveredPath == null) return AnalyticsLoadResult.NotFound;
            if (!string.Equals(Path.GetFileName(discoveredPath), matchId.ToString("N") + ".json", StringComparison.Ordinal))
                return AnalyticsLoadResult.InvalidRecord;
            if (!TryAttributes(discoveredPath, out var attributes))
                return AnalyticsLoadResult.NotFound;
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                return AnalyticsLoadResult.InvalidRecord;

            string payload;
            using (var stream = new FileStream(discoveredPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                long length = stream.Length;
                if (length <= 0 || length > AnalyticsStorageCodec.MaximumPayloadBytes)
                    return AnalyticsLoadResult.InvalidRecord;
                byte[] bytes = new byte[(int)length];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) return AnalyticsLoadResult.InvalidRecord;
                    offset += count;
                }
                if (stream.ReadByte() != -1) return AnalyticsLoadResult.InvalidRecord;
                try { payload = Utf8.GetString(bytes); }
                catch (DecoderFallbackException) { return AnalyticsLoadResult.InvalidRecord; }
            }

            if (!AnalyticsStorageCodec.TryDeserialize(payload, out var decoded) ||
                decoded.MatchId != matchId || decoded.Kind != discoveredKind)
                return AnalyticsLoadResult.InvalidRecord;

            document = decoded;
            json = payload;
            return AnalyticsLoadResult.Loaded;
        }

        private string CategoryPath(AnalyticsStoredCaptureKind kind)
        {
            switch (kind)
            {
                case AnalyticsStoredCaptureKind.Completed: return Path.Combine(RootDirectory, CompletedDirectory);
                case AnalyticsStoredCaptureKind.Aborted: return Path.Combine(RootDirectory, AbortedDirectory);
                case AnalyticsStoredCaptureKind.Partial: return Path.Combine(RootDirectory, PartialDirectory);
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private string RecordPath(AnalyticsStoredCaptureKind kind, Guid matchId) =>
            Path.Combine(CategoryPath(kind), matchId.ToString("N") + ".json");

        private static bool TryAttributes(string path, out FileAttributes attributes)
        {
            try
            {
                attributes = File.GetAttributes(path);
                return true;
            }
            catch (FileNotFoundException) { attributes = default; return false; }
            catch (DirectoryNotFoundException) { attributes = default; return false; }
        }

        private static bool DirectoryPresent(string path)
        {
            if (!TryAttributes(path, out var attributes)) return false;
            if ((attributes & FileAttributes.Directory) == 0 ||
                (attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Analytics directory is not a regular directory.");
            return true;
        }

        private static void EnsureDirectory(string path)
        {
            if (!DirectoryPresent(path)) Directory.CreateDirectory(path);
            if (!DirectoryPresent(path)) throw new IOException("Analytics directory unavailable.");
        }

        private static void RequireRegularFileOrMissing(string path)
        {
            if (TryAttributes(path, out var attributes) &&
                (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("Analytics lock is not a regular file.");
        }

        private static bool IsStorageError(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is SecurityException ||
            e is ArgumentException || e is NotSupportedException;
    }
}
