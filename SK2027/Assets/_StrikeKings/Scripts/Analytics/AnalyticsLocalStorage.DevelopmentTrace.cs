using System;
using System.IO;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // The other partial declaration owns intentional process-lifetime helpers.
    // This engine-free assembly cannot reference Unity lifecycle attributes.
#pragma warning disable UAL0010
    public sealed partial class AnalyticsLocalStorage
    {
#pragma warning restore UAL0010
        public const string DevelopmentTraceDirectory = "development-traces";

        // Explicit private diagnostic sidecar. Never called by ordinary Save,
        // discovery, balance analysis, export, or a gameplay observer.
        public AnalyticsSaveResult SaveDevelopmentCardTrace(AnalyticsRecorder recorder)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return AnalyticsSaveResult.DeferredDuringGameplayPublication;
#if UNITY_EDITOR
            if (recorder == null) return AnalyticsSaveResult.InvalidCapture;
            if (!Settings.CanPersistHiddenHandDetails(true) ||
                !Settings.CanExportHiddenHandDetails(true, true) ||
                !recorder.Settings.CanPersistHiddenHandDetails(true))
                return AnalyticsSaveResult.Disabled;
            var capture = recorder.CaptureClosure;
            if (capture == null) return AnalyticsSaveResult.CaptureNotClosed;
            if (capture.MatchId == Guid.Empty ||
                !recorder.TryBuildDevelopmentCardTrace(Settings, out string json))
                return AnalyticsSaveResult.InvalidCapture;
            var bytes = Utf8.GetBytes(json);
            if (bytes.Length == 0 || bytes.Length > AnalyticsRecorder.MaximumDevelopmentTraceBytes)
                return AnalyticsSaveResult.InvalidCapture;
            lock (ProcessWriterGate)
            {
                try
                {
                    RequirePrivateDirectoryChain(RootDirectory);
                    EnsureDirectory(RootDirectory);
                    RequirePrivateDirectoryChain(RootDirectory);
                    string lockPath = Path.Combine(RootDirectory, WriterLockFileName);
                    RequireRegularFileOrMissing(lockPath);
                    using (var writer = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    {
                        string folder = Path.Combine(RootDirectory, DevelopmentTraceDirectory);
                        EnsureDirectory(folder);
                        string destination = Path.Combine(folder, capture.MatchId.ToString("N") + ".json");
                        foreach (string path in Directory.EnumerateFileSystemEntries(folder))
                        {
                            if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase) ||
                                !Guid.TryParse(Path.GetFileNameWithoutExtension(path), out Guid id) ||
                                id != capture.MatchId) continue;
                            if (!string.Equals(path, destination, StringComparison.Ordinal))
                                return AnalyticsSaveResult.IdentityConflict;
                        }
                        if (TryAttributes(destination, out _))
                        {
                            RequireRegularFileOrMissing(destination);
                            using (var existing = File.OpenRead(destination))
                            {
                                if (existing.Length != bytes.Length) return AnalyticsSaveResult.IdentityConflict;
                                foreach (byte b in bytes)
                                    if (existing.ReadByte() != b) return AnalyticsSaveResult.IdentityConflict;
                                return AnalyticsSaveResult.AlreadyStored;
                            }
                        }
                        string temporary = Path.Combine(folder, "." + Guid.NewGuid().ToString("N") + ".tmp");
                        bool ownsTemporary = false;
                        try
                        {
                            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            {
                                ownsTemporary = true;
                                stream.Write(bytes, 0, bytes.Length);
                                stream.Flush(true);
                            }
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
                { return AnalyticsSaveResult.StorageUnavailable; }
            }
#else
            return AnalyticsSaveResult.Disabled;
#endif
        }

#if UNITY_EDITOR
        private static void RequirePrivateDirectoryChain(string path)
        {
            for (var directory = new DirectoryInfo(path); directory != null; directory = directory.Parent)
                DirectoryPresent(directory.FullName);
        }
#endif
    }
}
