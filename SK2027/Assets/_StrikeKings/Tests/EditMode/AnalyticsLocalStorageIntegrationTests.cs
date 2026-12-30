using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsLocalStorageIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class TemporaryRoot : IDisposable
    {
        public string PathName { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-Analytics-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(PathName)) Directory.Delete(PathName, true);
            else if (File.Exists(PathName)) File.Delete(PathName);
        }
    }

    private static AnalyticsSettings Enabled() => new AnalyticsSettings(
        collectionEnabled: true, localPersistenceEnabled: true);

    private static string Folder(AnalyticsStoredCaptureKind kind)
    {
        switch (kind)
        {
            case AnalyticsStoredCaptureKind.Completed: return AnalyticsLocalStorage.CompletedDirectory;
            case AnalyticsStoredCaptureKind.Aborted: return AnalyticsLocalStorage.AbortedDirectory;
            case AnalyticsStoredCaptureKind.Partial: return AnalyticsLocalStorage.PartialDirectory;
            default: throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private static string RecordPath(TemporaryRoot root, AnalyticsStoredCaptureKind kind, Guid id) =>
        Path.Combine(root.PathName, Folder(kind), id.ToString("N") + ".json");

    private static string[] PublishedFiles(TemporaryRoot root) =>
        Directory.GetFiles(root.PathName, "*.json", SearchOption.AllDirectories);

    private AnalyticsCaptureClosure Capture(AnalyticsStoredCaptureKind kind)
    {
        var controller = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var recorder = new AnalyticsRecorder(Enabled(), "storage-v1-test", "rules-test");
        Assert.That(recorder.TryAttach(controller), Is.True);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        int current = controller.ActivePlayer.PlayerId;
        Assert.That(controller.ResolveBeginDraw(current).Success, Is.True);
        Assert.That(controller.CompleteEnergyPhase(current).Success, Is.True);

        switch (kind)
        {
            case AnalyticsStoredCaptureKind.Completed:
                var loser = controller.PlayerTwo;
                var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
                Assert.That(controller.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
                break;
            case AnalyticsStoredCaptureKind.Aborted:
                Assert.That(controller.AbortMatch().Success, Is.True);
                break;
            case AnalyticsStoredCaptureKind.Partial:
                Assert.That(recorder.TryDetach(), Is.True);
                Assert.That(controller.AbortMatch().Success, Is.True);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(kind));
        }
        Assert.That(recorder.CaptureClosure, Is.Not.Null);
        return recorder.CaptureClosure;
    }

    [TestCase(AnalyticsStoredCaptureKind.Completed)]
    [TestCase(AnalyticsStoredCaptureKind.Aborted)]
    [TestCase(AnalyticsStoredCaptureKind.Partial)]
    public void FilePersistence_StoredCategoryAndRoundTripPreserveEntireCapture(AnalyticsStoredCaptureKind kind)
    {
        using var root = new TemporaryRoot();
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        var capture = Capture(kind);

        Assert.That(Directory.Exists(root.PathName), Is.False);
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
        string path = RecordPath(root, kind, capture.MatchId);
        Assert.That(File.Exists(path), Is.True);
        Assert.That(PublishedFiles(root), Is.EqualTo(new[] { path }));
        Assert.That(Directory.GetFiles(root.PathName, "*.tmp", SearchOption.AllDirectories), Is.Empty);

        var reopened = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(reopened.Load(capture.MatchId, out var loaded), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(loaded.Kind, Is.EqualTo(kind));
        Assert.That(loaded.StorageVersion, Is.EqualTo(AnalyticsStorageCodec.CurrentStorageVersion));
        Assert.That(loaded.MatchId, Is.EqualTo(capture.MatchId));
        Assert.That(loaded.Capture, Is.Not.SameAs(capture));
        Assert.That(loaded.Capture.EventTally.TotalEvents, Is.EqualTo(capture.EventTally.TotalEvents));
        Assert.That(loaded.CompletedRecord != null, Is.EqualTo(kind == AnalyticsStoredCaptureKind.Completed));
        Assert.That(AnalyticsStorageCodec.TrySerialize(Enabled(), loaded.Capture, out var encoded), Is.True);
        Assert.That(File.ReadAllText(path), Is.EqualTo(encoded));
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    public void FilePersistence_DisabledNewPersistenceDoesNotTouchDisk(bool collect, bool persist)
    {
        using var root = new TemporaryRoot();
        var store = new AnalyticsLocalStorage(root.PathName,
            new AnalyticsSettings(collect, persist, localExportEnabled: true));
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Disabled));
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [Test]
    public void FilePersistence_NullCaptureRejectedBeforeDiskAccess()
    {
        using var root = new TemporaryRoot();
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(store.Save(null), Is.EqualTo(AnalyticsSaveResult.InvalidCapture));
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [Test]
    public void FilePersistence_ReadWithoutCollectionOrPersistenceDoesNotChangeExistingBytes()
    {
        using var root = new TemporaryRoot();
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        var writer = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(writer.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
        string path = RecordPath(root, AnalyticsStoredCaptureKind.Aborted, capture.MatchId);
        byte[] original = File.ReadAllBytes(path);
        var reader = new AnalyticsLocalStorage(root.PathName, new AnalyticsSettings());
        Assert.That(reader.Load(capture.MatchId, out var stored), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(stored.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Aborted));
        Assert.That(reader.Save(capture), Is.EqualTo(AnalyticsSaveResult.Disabled));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
    }

    [Test]
    public void FilePersistence_DuplicateFromNewInstanceDoesNotRewrite()
    {
        using var root = new TemporaryRoot();
        var capture = Capture(AnalyticsStoredCaptureKind.Completed);
        var first = new AnalyticsLocalStorage(root.PathName, Enabled());
        var second = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(first.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
        string path = RecordPath(root, AnalyticsStoredCaptureKind.Completed, capture.MatchId);
        byte[] original = File.ReadAllBytes(path);
        DateTime writeTime = File.GetLastWriteTimeUtc(path);
        Assert.That(second.Save(capture), Is.EqualTo(AnalyticsSaveResult.AlreadyStored));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
        Assert.That(File.GetLastWriteTimeUtc(path), Is.EqualTo(writeTime));
        Assert.That(PublishedFiles(root).Length, Is.EqualTo(1));
    }

    [Test]
    public void FilePersistence_ConcurrentWritersProduceExactlyOneRecord()
    {
        using var root = new TemporaryRoot();
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        var first = new AnalyticsLocalStorage(root.PathName, Enabled());
        var second = new AnalyticsLocalStorage(root.PathName, Enabled());
        var a = Task.Run(() => first.Save(capture));
        var b = Task.Run(() => second.Save(capture));
        Task.WaitAll(a, b);
        Assert.That(new[] { a.Result, b.Result }, Is.EquivalentTo(new[]
            { AnalyticsSaveResult.Saved, AnalyticsSaveResult.AlreadyStored }));
        Assert.That(PublishedFiles(root).Length, Is.EqualTo(1));
        Assert.That(first.Load(capture.MatchId, out _), Is.EqualTo(AnalyticsLoadResult.Loaded));
    }

    [Test]
    public void FilePersistence_DifferentValidPayloadForSameIdentityIsConflict()
    {
        using var root = new TemporaryRoot();
        var capture = Capture(AnalyticsStoredCaptureKind.Completed);
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
        string path = RecordPath(root, AnalyticsStoredCaptureKind.Completed, capture.MatchId);
        string original = File.ReadAllText(path);
        string changed = original.Replace("storage-v1-test", "storage-alternate-test");
        Assert.That(changed, Is.Not.EqualTo(original));
        Assert.That(AnalyticsStorageCodec.TryDeserialize(changed, out var alternate), Is.True);
        Assert.That(alternate.MatchId, Is.EqualTo(capture.MatchId));
        Assert.That(store.Save(alternate.Capture), Is.EqualTo(AnalyticsSaveResult.IdentityConflict));
        Assert.That(File.ReadAllText(path), Is.EqualTo(original));
    }

    [Test]
    public void FilePersistence_MultipleCategoryFilesForSameIdentityAreRejected()
    {
        using var root = new TemporaryRoot();
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
        string correct = RecordPath(root, AnalyticsStoredCaptureKind.Aborted, capture.MatchId);
        string duplicate = RecordPath(root, AnalyticsStoredCaptureKind.Partial, capture.MatchId);
        Directory.CreateDirectory(Path.GetDirectoryName(duplicate));
        File.Copy(correct, duplicate);
        Assert.That(store.Load(capture.MatchId, out var loaded), Is.EqualTo(AnalyticsLoadResult.IdentityConflict));
        Assert.That(loaded, Is.Null);
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.IdentityConflict));
        Assert.That(PublishedFiles(root).Length, Is.EqualTo(2));
    }

    [Test]
    public void FilePersistence_MisplacedCategoryIsNotLoadedOrOverwritten()
    {
        using var root = new TemporaryRoot();
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
        string correct = RecordPath(root, AnalyticsStoredCaptureKind.Aborted, capture.MatchId);
        string wrong = RecordPath(root, AnalyticsStoredCaptureKind.Completed, capture.MatchId);
        Directory.CreateDirectory(Path.GetDirectoryName(wrong));
        File.Move(correct, wrong);
        Assert.That(store.Load(capture.MatchId, out var loaded), Is.EqualTo(AnalyticsLoadResult.InvalidRecord));
        Assert.That(loaded, Is.Null);
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.InvalidExistingRecord));
        Assert.That(File.Exists(correct), Is.False);
        Assert.That(File.Exists(wrong), Is.True);
    }

    [Test]
    public void FilePersistence_FilenameIdentityMustMatchDocumentIdentity()
    {
        using var root = new TemporaryRoot();
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
        Guid other = Guid.NewGuid();
        File.Copy(RecordPath(root, AnalyticsStoredCaptureKind.Aborted, capture.MatchId),
            RecordPath(root, AnalyticsStoredCaptureKind.Aborted, other));
        Assert.That(store.Load(other, out var loaded), Is.EqualTo(AnalyticsLoadResult.InvalidRecord));
        Assert.That(loaded, Is.Null);
        Assert.That(store.Load(capture.MatchId, out _), Is.EqualTo(AnalyticsLoadResult.Loaded));
    }

    [TestCase("malformed")]
    [TestCase("unsupported-version")]
    [TestCase("invalid-utf8")]
    [TestCase("oversized")]
    public void FilePersistence_CorruptExistingRecordIsPreservedAndRejected(string fault)
    {
        using var root = new TemporaryRoot();
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
        string path = RecordPath(root, AnalyticsStoredCaptureKind.Aborted, capture.MatchId);
        if (fault == "oversized")
        {
            using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
            stream.SetLength((long)AnalyticsStorageCodec.MaximumPayloadBytes + 1);
        }
        else if (fault == "invalid-utf8") File.WriteAllBytes(path, new byte[] { 0xff, 0xfe, 0xff });
        else if (fault == "malformed") File.WriteAllText(path, "{ broken");
        else
        {
            string original = File.ReadAllText(path);
            Assert.That(original, Does.Contain("\"StorageVersion\":1"));
            File.WriteAllText(path, original.Replace("\"StorageVersion\":1", "\"StorageVersion\":999"));
        }

        long length = new FileInfo(path).Length;
        DateTime modified = File.GetLastWriteTimeUtc(path);
        Assert.That(store.Load(capture.MatchId, out var loaded), Is.EqualTo(AnalyticsLoadResult.InvalidRecord));
        Assert.That(loaded, Is.Null);
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.InvalidExistingRecord));
        Assert.That(new FileInfo(path).Length, Is.EqualTo(length));
        Assert.That(File.GetLastWriteTimeUtc(path), Is.EqualTo(modified));
    }

    [Test]
    public void FilePersistence_AbsentRootAndEmptyIdentityReadDoesNotCreateAnything()
    {
        using var root = new TemporaryRoot();
        var store = new AnalyticsLocalStorage(root.PathName, new AnalyticsSettings());
        Assert.That(store.Load(Guid.Empty, out var invalid), Is.EqualTo(AnalyticsLoadResult.InvalidIdentity));
        Assert.That(invalid, Is.Null);
        Assert.That(store.Load(Guid.NewGuid(), out var absent), Is.EqualTo(AnalyticsLoadResult.NotFound));
        Assert.That(absent, Is.Null);
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [Test]
    public void FilePersistence_AbandonedTemporaryFileIsIgnoredAndNeverDeletedAsRecord()
    {
        using var root = new TemporaryRoot();
        var capture = Capture(AnalyticsStoredCaptureKind.Partial);
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        string folder = Path.Combine(root.PathName, AnalyticsLocalStorage.PartialDirectory);
        Directory.CreateDirectory(folder);
        string orphan = Path.Combine(folder, "." + capture.MatchId.ToString("N") + ".stale.tmp");
        File.WriteAllText(orphan, "partial write");
        Assert.That(store.Load(capture.MatchId, out _), Is.EqualTo(AnalyticsLoadResult.NotFound));
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
        Assert.That(File.ReadAllText(orphan), Is.EqualTo("partial write"));
        Assert.That(PublishedFiles(root).Length, Is.EqualTo(1));
    }

    [Test]
    public void FilePersistence_RootFileCollisionFailsWithoutChangingRootFile()
    {
        using var root = new TemporaryRoot();
        File.WriteAllText(root.PathName, "existing unrelated file");
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.StorageUnavailable));
        Assert.That(store.Load(capture.MatchId, out var loaded), Is.EqualTo(AnalyticsLoadResult.StorageUnavailable));
        Assert.That(loaded, Is.Null);
        Assert.That(File.ReadAllText(root.PathName), Is.EqualTo("existing unrelated file"));
    }

    [Test]
    public void FilePersistence_BlockedCategoryDoesNotPublishAndCanRetry()
    {
        using var root = new TemporaryRoot();
        Directory.CreateDirectory(root.PathName);
        string blocked = Path.Combine(root.PathName, AnalyticsLocalStorage.AbortedDirectory);
        File.WriteAllText(blocked, "unrelated");
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.StorageUnavailable));
        Assert.That(File.ReadAllText(blocked), Is.EqualTo("unrelated"));
        Assert.That(PublishedFiles(root), Is.Empty);
        File.Delete(blocked);
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
    }

    [Test]
    public void FilePersistence_LockContentionFailsWithoutPublishingAndAllowsRetry()
    {
        using var root = new TemporaryRoot();
        Directory.CreateDirectory(root.PathName);
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        string lockPath = Path.Combine(root.PathName, AnalyticsLocalStorage.WriterLockFileName);
        using (var held = new FileStream(lockPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.StorageUnavailable));
            Assert.That(PublishedFiles(root), Is.Empty);
        }
        Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
    }

    [TestCase("")]
    [TestCase("relative/analytics")]
    public void FilePersistence_RejectsNonAbsoluteRoot(string path)
    {
        Assert.Throws<ArgumentException>(() => new AnalyticsLocalStorage(path, Enabled()));
    }

    [Test]
    public void FilePersistence_DifferentMatchesInSameRootRemainIndependentlyReadable()
    {
        using var root = new TemporaryRoot();
        var a = Capture(AnalyticsStoredCaptureKind.Completed);
        var b = Capture(AnalyticsStoredCaptureKind.Aborted);
        Assert.That(a.MatchId, Is.Not.EqualTo(b.MatchId));
        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(store.Save(a), Is.EqualTo(AnalyticsSaveResult.Saved));
        Assert.That(store.Save(b), Is.EqualTo(AnalyticsSaveResult.Saved));
        Assert.That(PublishedFiles(root).Length, Is.EqualTo(2));
        Assert.That(store.Load(a.MatchId, out var loadedA), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(store.Load(b.MatchId, out var loadedB), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(loadedA.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Completed));
        Assert.That(loadedB.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Aborted));
    }

    [Test]
    public void FilePersistence_FailureCannotMutateLiveMatchOrFrozenCapture()
    {
        using var root = new TemporaryRoot();
        File.WriteAllText(root.PathName, "blocked");
        var controller = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var recorder = new AnalyticsRecorder(Enabled());
        Assert.That(recorder.TryAttach(controller), Is.True);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        Assert.That(recorder.TryDetach(), Is.True);
        var frozen = recorder.CaptureClosure;
        var status = controller.Status;
        long events = controller.GameplayEventCount;
        var active = controller.ActivePlayer;

        var store = new AnalyticsLocalStorage(root.PathName, Enabled());
        Assert.That(store.Save(frozen), Is.EqualTo(AnalyticsSaveResult.StorageUnavailable));
        Assert.That(controller.Status, Is.EqualTo(status));
        Assert.That(controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(controller.ActivePlayer, Is.SameAs(active));
        Assert.That(recorder.CaptureClosure, Is.SameAs(frozen));
        Assert.That(controller.AbortMatch().Success, Is.True);
        Assert.That(frozen.IsPartial, Is.True);
    }
}
