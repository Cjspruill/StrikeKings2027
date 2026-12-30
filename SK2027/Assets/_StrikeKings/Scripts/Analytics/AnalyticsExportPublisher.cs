using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public enum AnalyticsExportPublicationStatus
    {
        Published,
        AlreadyPublished,
        Disabled,
        DeferredDuringGameplayPublication,
        InvalidIdentity,
        BuildRejected,
        IdentityConflict,
        StorageUnavailable
    }

    public sealed class AnalyticsExportPublicationResult
    {
        public AnalyticsExportPublicationStatus Status { get; }
        public Guid ExportId { get; }
        public string PublishedDirectory { get; }
        public AnalyticsExportResult BuildResult { get; }
        public bool IsPublished => Status == AnalyticsExportPublicationStatus.Published ||
                                   Status == AnalyticsExportPublicationStatus.AlreadyPublished;

        internal AnalyticsExportPublicationResult(AnalyticsExportPublicationStatus status,
            Guid exportId, AnalyticsExportResult buildResult, string publishedDirectory = null)
        {
            Status = status;
            ExportId = exportId;
            BuildResult = buildResult;
            PublishedDirectory = publishedDirectory;
        }
    }

    // Explicit host operation, never a gameplay observer. One immutable bundle
    // per caller-supplied identity. The process gate only coordinates writers;
    // it contains no match state and intentionally survives play sessions.
#pragma warning disable UAL0010, UAL0013
    public sealed class AnalyticsExportPublisher
    {
        public const string WriterLockFileName = ".writer.lock";
        private static readonly object ProcessWriterGate = new object();
#pragma warning restore UAL0010, UAL0013

        private readonly AnalyticsLocalStorage storage;
        private readonly AnalyticsExportBuilder builder;
        public string RootDirectory { get; }

        // Trusted host supplies a dedicated absolute root, disjoint from the
        // capture store. Construction performs no filesystem operations.
        public AnalyticsExportPublisher(AnalyticsLocalStorage storage, string rootDirectory)
        {
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
            if (string.IsNullOrWhiteSpace(rootDirectory) || !Path.IsPathRooted(rootDirectory))
                throw new ArgumentException("An absolute export root is required.", nameof(rootDirectory));
            string prefix = Path.GetPathRoot(rootDirectory);
            if (string.IsNullOrEmpty(prefix) ||
                (Path.DirectorySeparatorChar == '\\' && prefix.Length == 1) ||
                (!prefix.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) &&
                 !prefix.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal)))
                throw new ArgumentException("Drive-relative export roots are not supported.", nameof(rootDirectory));

            RootDirectory = Path.GetFullPath(rootDirectory);
            if (ContainsPath(RootDirectory, storage.RootDirectory) ||
                ContainsPath(storage.RootDirectory, RootDirectory))
                throw new ArgumentException("Export and capture roots must be disjoint.", nameof(rootDirectory));
            builder = new AnalyticsExportBuilder(storage);
        }

        public AnalyticsExportPublicationResult Publish(Guid exportId, AnalyticsExportFormat format,
            AnalyticsRecordQuery query = null, bool skipInvalidRecords = false) =>
            Publish(exportId, format, query, skipInvalidRecords, null);

        // Internal fault checkpoint for Edit Mode integration tests. Public
        // callers cannot install callbacks; ordinary publication never does.
        // Checkpoint runs only after a file has been closed and flushed.
        internal AnalyticsExportPublicationResult Publish(Guid exportId, AnalyticsExportFormat format,
            AnalyticsRecordQuery query, bool skipInvalidRecords, Action<int> afterStagedFile) =>
            PublishCore(exportId, format, query, skipInvalidRecords, false, afterStagedFile);

        // Separate report projection, identical atomic destination and identity
        // guarantees. An ID already used for a raw bundle cannot be overwritten.
        public AnalyticsExportPublicationResult PublishBalance(Guid exportId, AnalyticsExportFormat format,
            AnalyticsRecordQuery query = null, bool skipInvalidRecords = false) =>
            PublishCore(exportId, format, query, skipInvalidRecords, true, null);

        internal AnalyticsExportPublicationResult PublishBalance(Guid exportId, AnalyticsExportFormat format,
            AnalyticsRecordQuery query, bool skipInvalidRecords, Action<int> afterStagedFile) =>
            PublishCore(exportId, format, query, skipInvalidRecords, true, afterStagedFile);

        private AnalyticsExportResult Build(AnalyticsExportFormat format, AnalyticsRecordQuery query,
            bool skipInvalidRecords, bool balance) => balance
            ? new AnalyticsBalanceReportBuilder(storage).Build(format, query, skipInvalidRecords)
            : builder.Build(format, query, skipInvalidRecords);

        private AnalyticsExportPublicationResult PublishCore(Guid exportId, AnalyticsExportFormat format,
            AnalyticsRecordQuery query, bool skipInvalidRecords, bool balance, Action<int> afterStagedFile)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return Result(AnalyticsExportPublicationStatus.DeferredDuringGameplayPublication, exportId);
            if (!storage.Settings.CanExportLocalRecords)
                return Result(AnalyticsExportPublicationStatus.Disabled, exportId);
            if (exportId == Guid.Empty)
                return Result(AnalyticsExportPublicationStatus.InvalidIdentity, exportId);

            if (!Enum.IsDefined(typeof(AnalyticsExportFormat), format))
                return Result(AnalyticsExportPublicationStatus.BuildRejected, exportId,
                    Build(format, query, skipInvalidRecords, balance));

            // Reject linked ancestors before writing or reading through a
            // redirected capture root. Builder owns discovery validation.
            // This is not a sandbox against hostile concurrent FS mutation.
            try
            {
                RequireUnlinkedChain(Path.GetDirectoryName(TrimTrailing(storage.RootDirectory)));
                RequireUnlinkedChain(RootDirectory);
            }
            catch (Exception e) when (IsStorageError(e))
            {
                return Result(AnalyticsExportPublicationStatus.StorageUnavailable, exportId);
            }

            var build = Build(format, query, skipInvalidRecords, balance);
            if (build.Status != AnalyticsExportStatus.Success)
                return Result(AnalyticsExportPublicationStatus.BuildRejected, exportId, build);

            lock (ProcessWriterGate)
            {
                try
                {
                    RequireUnlinkedChain(RootDirectory);
                    Directory.CreateDirectory(RootDirectory);
                    RequireUnlinkedChain(RootDirectory);
                    string lockPath = Path.Combine(RootDirectory, WriterLockFileName);
                    if (TryAttributes(lockPath, out var attributes) &&
                        (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                        return Result(AnalyticsExportPublicationStatus.StorageUnavailable, exportId, build);

                    // Persistent lock coordinates cooperating processes.
                    // Never delete it, even after failures.
                    using (var writerLock = new FileStream(lockPath, FileMode.OpenOrCreate,
                        FileAccess.ReadWrite, FileShare.None))
                    {
                        string destination = Path.Combine(RootDirectory, exportId.ToString("N"));
                        string existing = null;
                        foreach (string path in Directory.EnumerateFileSystemEntries(RootDirectory))
                        {
                            if (!Guid.TryParse(Path.GetFileName(path), out Guid found) || found != exportId)
                                continue;
                            if (existing != null)
                                return Result(AnalyticsExportPublicationStatus.IdentityConflict, exportId, build);
                            existing = path;
                        }
                        if (existing != null)
                        {
                            if (!string.Equals(Path.GetFileName(existing), exportId.ToString("N"), StringComparison.Ordinal) ||
                                !BundleEquals(existing, build))
                                return Result(AnalyticsExportPublicationStatus.IdentityConflict, exportId, build);
                            return Result(AnalyticsExportPublicationStatus.AlreadyPublished, exportId, build, destination);
                        }

                        string staging = Path.Combine(RootDirectory, "." + exportId.ToString("N") +
                            "." + Guid.NewGuid().ToString("N") + ".tmp");
                        if (TryAttributes(staging, out _))
                            return Result(AnalyticsExportPublicationStatus.StorageUnavailable, exportId, build);
                        bool ownsStaging = false;
                        var ownedFiles = new List<string>(build.Files.Count);
                        try
                        {
                            Directory.CreateDirectory(staging);
                            ownsStaging = true;
                            RequireUnlinkedChain(staging);
                            foreach (var file in build.Files)
                            {
                                // Names originate exclusively from the validated
                                // builder, not raw record fields or host input.
                                byte[] bytes = AnalyticsExportBuilder.Utf8.GetBytes(file.Content);
                                string stagedFile = Path.Combine(staging, file.FileName);
                                using (var stream = new FileStream(stagedFile,
                                    FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                {
                                    ownedFiles.Add(stagedFile);
                                    stream.Write(bytes, 0, bytes.Length);
                                    stream.Flush(true);
                                }
                                afterStagedFile?.Invoke(ownedFiles.Count);
                            }

                            // Same-parent directory rename is the publication
                            // boundary; never replace an existing destination.
                            Directory.Move(staging, destination);
                            ownsStaging = false;
                            return Result(AnalyticsExportPublicationStatus.Published, exportId, build, destination);
                        }
                        finally
                        {
                            if (ownsStaging) CleanupStaging(staging, ownedFiles);
                        }
                    }
                }
                catch (Exception e) when (IsStorageError(e))
                {
                    return Result(AnalyticsExportPublicationStatus.StorageUnavailable, exportId, build);
                }
            }
        }

        private static AnalyticsExportPublicationResult Result(AnalyticsExportPublicationStatus status,
            Guid id, AnalyticsExportResult build = null, string path = null) =>
            new AnalyticsExportPublicationResult(status, id, build, path);

        private static string TrimTrailing(string path)
        {
            string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string root = Path.GetPathRoot(path);
            return trimmed.Length < root.Length ? root : trimmed;
        }

        private static bool ContainsPath(string parent, string child)
        {
            parent = TrimTrailing(parent);
            child = TrimTrailing(child);
            // Conservative across case-sensitive and case-insensitive volumes.
            if (string.Equals(parent, child, StringComparison.OrdinalIgnoreCase)) return true;
            if (!parent.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                parent += Path.DirectorySeparatorChar;
            return child.StartsWith(parent, StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryAttributes(string path, out FileAttributes attributes)
        {
            try { attributes = File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { attributes = default; return false; }
            catch (DirectoryNotFoundException) { attributes = default; return false; }
        }

        private static void RequireUnlinkedChain(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            path = TrimTrailing(path);
            if (TryAttributes(path, out var attributes) &&
                (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("Export directory chain is not a regular directory.");
            string parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent) && !string.Equals(parent, path, StringComparison.Ordinal))
                RequireUnlinkedChain(parent);
        }

        private static bool BundleEquals(string path, AnalyticsExportResult build)
        {
            if (!TryAttributes(path, out var attributes) ||
                (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                return false;

            int count = 0;
            foreach (string entry in Directory.EnumerateFileSystemEntries(path))
            {
                count++;
                if (count > build.Files.Count) return false;
                AnalyticsExportFile expected = null;
                foreach (var file in build.Files)
                    if (string.Equals(Path.GetFileName(entry), file.FileName, StringComparison.Ordinal))
                    { expected = file; break; }
                if (expected == null || !TryAttributes(entry, out attributes) ||
                    (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    return false;
                if (!FileEquals(entry, expected)) return false;
            }
            return count == build.Files.Count;
        }

        private static bool FileEquals(string path, AnalyticsExportFile expected)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length != expected.Utf8ByteCount) return false;
                byte[] bytes = AnalyticsExportBuilder.Utf8.GetBytes(expected.Content);
                byte[] buffer = new byte[8192];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int read = stream.Read(buffer, 0, Math.Min(buffer.Length, bytes.Length - offset));
                    if (read <= 0) return false;
                    for (int i = 0; i < read; i++)
                        if (buffer[i] != bytes[offset + i]) return false;
                    offset += read;
                }
                return stream.ReadByte() == -1;
            }
        }

        private static void CleanupStaging(string path, List<string> ownedFiles)
        {
            // Best effort; never delete unknown files, other staging
            // directories, or anything from a published identity.
            try
            {
                RequireUnlinkedChain(path);
                foreach (string entry in ownedFiles)
                {
                    // A failed delete must not prevent cleanup of the other
                    // files. Never recurse or remove an unexpected entry.
                    try
                    {
                        if (TryAttributes(entry, out var attributes) &&
                            (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0)
                            File.Delete(entry);
                    }
                    catch (Exception e) when (IsStorageError(e)) { }
                }
                Directory.Delete(path, false);
            }
            catch (Exception e) when (IsStorageError(e)) { }
        }

        private static bool IsStorageError(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is SecurityException ||
            e is ArgumentException || e is NotSupportedException;
    }
}
