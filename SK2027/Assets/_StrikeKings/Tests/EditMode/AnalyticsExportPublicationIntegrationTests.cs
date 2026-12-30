using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsExportPublicationIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class Roots : IDisposable
    {
        public string BasePath { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-Publication-" + Guid.NewGuid().ToString("N"));
        public string Source => Path.Combine(BasePath, "captures");
        public string Destination => Path.Combine(BasePath, "exports");
        public AnalyticsLocalStorage Writer => new AnalyticsLocalStorage(Source, CapturePolicy());
        public AnalyticsExportPublisher Publisher(bool enabled = true) =>
            new AnalyticsExportPublisher(new AnalyticsLocalStorage(Source,
                new AnalyticsSettings(localExportEnabled: enabled)), Destination);
        public string Bundle(Guid id) => Path.Combine(Destination, id.ToString("N"));
        public void Dispose()
        {
            if (Directory.Exists(BasePath)) Directory.Delete(BasePath, true);
        }
    }

    private sealed class Callback : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> action;
        public Callback(Action<GameplayEvent> action) { this.action = action; }
        public void OnGameplayEvent(GameplayEvent entry) => action(entry);
    }

    private static AnalyticsSettings CapturePolicy() =>
        new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true);

    private Guid Save(Roots roots, bool completed = false)
    {
        var c = CreateMatch("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer);
        using var recorder = new AnalyticsRecorder(CapturePolicy(), "publication-test", "rules-test");
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        if (completed)
        {
            Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
            Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
            var loser = c.PlayerTwo;
            var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
            Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        }
        else Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(roots.Writer.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
        return recorder.CaptureClosure.MatchId;
    }

    private static void AssertBundle(AnalyticsExportPublicationResult result, Roots roots,
        Guid id, int records, AnalyticsExportFormat format)
    {
        Assert.That(result.IsPublished, Is.True);
        Assert.That(result.ExportId, Is.EqualTo(id));
        Assert.That(result.PublishedDirectory, Is.EqualTo(roots.Bundle(id)));
        Assert.That(result.BuildResult.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        Assert.That(result.BuildResult.RecordCount, Is.EqualTo(records));
        Assert.That(result.BuildResult.Format, Is.EqualTo(format));
        Assert.That(Directory.GetDirectories(result.PublishedDirectory), Is.Empty);
        Assert.That(Directory.GetFiles(result.PublishedDirectory).Select(Path.GetFileName),
            Is.EquivalentTo(result.BuildResult.Files.Select(x => x.FileName)));
        Assert.That(result.BuildResult.Files.Count, Is.EqualTo(format == AnalyticsExportFormat.Json ? 1 : 14));
        foreach (var file in result.BuildResult.Files)
        {
            var actual = File.ReadAllBytes(Path.Combine(result.PublishedDirectory, file.FileName));
            Assert.That(actual, Is.EqualTo(new UTF8Encoding(false, true).GetBytes(file.Content)));
            Assert.That(actual.Length, Is.EqualTo(file.Utf8ByteCount));
        }
        Assert.That(Directory.GetDirectories(roots.Destination).Any(x => x.EndsWith(".tmp")), Is.False);
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportPublication_DisabledDoesNotReadOrCreateRoots(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        var result = roots.Publisher(false).Publish(Guid.NewGuid(), format);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.Disabled));
        Assert.That(result.BuildResult, Is.Null);
        Assert.That(result.PublishedDirectory, Is.Null);
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportPublication_EmptySelectionPublishesCompleteBundleWithoutCreatingSource(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        Guid id = Guid.NewGuid();
        var result = roots.Publisher().Publish(id, format);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
        AssertBundle(result, roots, id, 0, format);
        Assert.That(Directory.Exists(roots.Source), Is.False);
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportPublication_CaptureBytesAndInventoryRemainUnchanged(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        var matchId = Save(roots);
        string path = Path.Combine(roots.Source, AnalyticsLocalStorage.AbortedDirectory, matchId.ToString("N") + ".json");
        byte[] original = File.ReadAllBytes(path);
        string[] before = Directory.GetFiles(roots.Source, "*", SearchOption.AllDirectories);
        Guid id = Guid.NewGuid();
        var result = roots.Publisher().Publish(id, format);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
        AssertBundle(result, roots, id, 1, format);
        Assert.That(result.BuildResult.Files.Any(x => x.Content.Contains(matchId.ToString("D"))), Is.True);
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
        Assert.That(Directory.GetFiles(roots.Source, "*", SearchOption.AllDirectories), Is.EquivalentTo(before));
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportPublication_QueryIsAppliedBeforePublishing(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        var wanted = Save(roots, completed: true);
        var excluded = Save(roots);
        Guid id = Guid.NewGuid();
        var result = roots.Publisher().Publish(id, format, new AnalyticsRecordQuery(
            kind: AnalyticsStoredCaptureKind.Completed, fighterId: "fighter_abraxas"));
        AssertBundle(result, roots, id, 1, format);
        Assert.That(result.BuildResult.Files.Any(x => x.Content.Contains(wanted.ToString("D"))), Is.True);
        Assert.That(result.BuildResult.Files.Any(x => x.Content.Contains(excluded.ToString("D"))), Is.False);
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportPublication_ExactRetryAcrossInstancesIsIdempotent(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        Save(roots);
        Guid id = Guid.NewGuid();
        var first = roots.Publisher().Publish(id, format);
        AssertBundle(first, roots, id, 1, format);
        string firstFile = Path.Combine(first.PublishedDirectory, first.BuildResult.Files[0].FileName);
        var stamp = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(firstFile, stamp);
        stamp = File.GetLastWriteTimeUtc(firstFile);
        var retry = roots.Publisher().Publish(id, format);
        Assert.That(retry.Status, Is.EqualTo(AnalyticsExportPublicationStatus.AlreadyPublished));
        AssertBundle(retry, roots, id, 1, format);
        Assert.That(File.GetLastWriteTimeUtc(firstFile), Is.EqualTo(stamp));
        Assert.That(Directory.GetDirectories(roots.Destination).Length, Is.EqualTo(1));
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportPublication_ChangedCaptureSetCannotOverwriteExistingIdentity(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        Guid id = Guid.NewGuid();
        var first = roots.Publisher().Publish(id, format);
        AssertBundle(first, roots, id, 0, format);
        Save(roots);
        var retry = roots.Publisher().Publish(id, format);
        Assert.That(retry.Status, Is.EqualTo(AnalyticsExportPublicationStatus.IdentityConflict));
        Assert.That(retry.PublishedDirectory, Is.Null);
        Assert.That(retry.BuildResult.RecordCount, Is.EqualTo(1));
        AssertBundle(first, roots, id, 0, format);
    }

    [Test]
    public void ExportPublication_DifferentFormatRequiresNewIdentity()
    {
        using var roots = new Roots();
        Guid id = Guid.NewGuid();
        var json = roots.Publisher().Publish(id, AnalyticsExportFormat.Json);
        Assert.That(roots.Publisher().Publish(id, AnalyticsExportFormat.Csv).Status,
            Is.EqualTo(AnalyticsExportPublicationStatus.IdentityConflict));
        Guid second = Guid.NewGuid();
        var csv = roots.Publisher().Publish(second, AnalyticsExportFormat.Csv);
        AssertBundle(json, roots, id, 0, AnalyticsExportFormat.Json);
        AssertBundle(csv, roots, second, 0, AnalyticsExportFormat.Csv);
        Assert.That(Directory.GetDirectories(roots.Destination).Length, Is.EqualTo(2));
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportPublication_StrictFailureAndExplicitValidOnlyPublication(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        Save(roots, completed: true);
        var bad = Save(roots);
        string path = Path.Combine(roots.Source, AnalyticsLocalStorage.AbortedDirectory, bad.ToString("N") + ".json");
        File.WriteAllText(path, "{broken");
        Guid id = Guid.NewGuid();
        var strict = roots.Publisher().Publish(id, format);
        Assert.That(strict.Status, Is.EqualTo(AnalyticsExportPublicationStatus.BuildRejected));
        Assert.That(strict.BuildResult.Status, Is.EqualTo(AnalyticsExportStatus.InvalidStoredRecords));
        Assert.That(Directory.Exists(roots.Destination), Is.False);
        var skipped = roots.Publisher().Publish(id, format, skipInvalidRecords: true);
        AssertBundle(skipped, roots, id, 1, format);
        Assert.That(skipped.BuildResult.Issues.Single().MatchId, Is.EqualTo(bad));
        Assert.That(File.ReadAllText(path), Is.EqualTo("{broken"));
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportPublication_IncompleteDiscoveryDoesNotPublish(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        Directory.CreateDirectory(roots.BasePath);
        File.WriteAllText(roots.Source, "obstruction");
        var result = roots.Publisher().Publish(Guid.NewGuid(), format, skipInvalidRecords: true);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.BuildRejected));
        Assert.That(result.BuildResult.Status, Is.EqualTo(AnalyticsExportStatus.DiscoveryIncomplete));
        Assert.That(Directory.Exists(roots.Destination), Is.False);
    }

    [Test]
    public void ExportPublication_InvalidIdentityDoesNotTouchFilesystem()
    {
        using var roots = new Roots();
        var result = roots.Publisher().Publish(Guid.Empty, AnalyticsExportFormat.Json);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.InvalidIdentity));
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
    }

    [Test]
    public void ExportPublication_UnknownFormatCannotPublish()
    {
        using var roots = new Roots();
        var result = roots.Publisher().Publish(Guid.NewGuid(), (AnalyticsExportFormat)99);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.BuildRejected));
        Assert.That(result.BuildResult.Status, Is.EqualTo(AnalyticsExportStatus.InvalidFormat));
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
    }

    [TestCase("same")]
    [TestCase("nested")]
    [TestCase("parent")]
    [TestCase("relative")]
    public void ExportPublication_RejectsUnsafeRootConfiguration(string kind)
    {
        using var roots = new Roots();
        string path = kind == "same" ? roots.Source + Path.DirectorySeparatorChar :
            kind == "nested" ? Path.Combine(roots.Source, "exports") :
            kind == "parent" ? roots.BasePath : "relative-exports";
        Assert.Throws<ArgumentException>(() => new AnalyticsExportPublisher(roots.Writer, path));
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
    }

    [Test]
    public void ExportPublication_SiblingWithSharedPrefixIsAllowedAndConstructionIsReadOnly()
    {
        using var roots = new Roots();
        string sibling = roots.Source + "-exports";
        var publisher = new AnalyticsExportPublisher(roots.Writer, sibling);
        Assert.That(publisher.RootDirectory, Is.EqualTo(sibling));
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
    }

    [Test]
    public void ExportPublication_LockDirectoryIsNeverReplaced()
    {
        using var roots = new Roots();
        string lockPath = Path.Combine(roots.Destination, AnalyticsExportPublisher.WriterLockFileName);
        Directory.CreateDirectory(lockPath);
        File.WriteAllText(Path.Combine(lockPath, "original.txt"), "original");
        Guid id = Guid.NewGuid();
        var result = roots.Publisher().Publish(id, AnalyticsExportFormat.Json);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.StorageUnavailable));
        Assert.That(Directory.Exists(roots.Bundle(id)), Is.False);
        Assert.That(File.ReadAllText(Path.Combine(lockPath, "original.txt")), Is.EqualTo("original"));
    }

    [Test]
    public void ExportPublication_DestinationRootFileIsNotModified()
    {
        using var roots = new Roots();
        Directory.CreateDirectory(roots.BasePath);
        File.WriteAllText(roots.Destination, "original");
        var result = roots.Publisher().Publish(Guid.NewGuid(), AnalyticsExportFormat.Json);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.StorageUnavailable));
        Assert.That(result.PublishedDirectory, Is.Null);
        Assert.That(File.ReadAllText(roots.Destination), Is.EqualTo("original"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ExportPublication_IdentityObstructionsArePreserved(bool alias)
    {
        using var roots = new Roots();
        Directory.CreateDirectory(roots.Destination);
        Guid id = Guid.NewGuid();
        string path = alias ? Path.Combine(roots.Destination, id.ToString("D")) : roots.Bundle(id);
        File.WriteAllText(path, "original");
        var result = roots.Publisher().Publish(id, AnalyticsExportFormat.Json);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.IdentityConflict));
        Assert.That(File.ReadAllText(path), Is.EqualTo("original"));
        Assert.That(Directory.GetDirectories(roots.Destination), Is.Empty);
    }

    [TestCase("extra")]
    [TestCase("missing")]
    [TestCase("changed")]
    [TestCase("subdirectory")]
    [TestCase("changedSameLength")]
    public void ExportPublication_DamagedBundleIsNeverRepairedOrOverwritten(string damage)
    {
        using var roots = new Roots();
        Guid id = Guid.NewGuid();
        var first = roots.Publisher().Publish(id, AnalyticsExportFormat.Csv);
        AssertBundle(first, roots, id, 0, AnalyticsExportFormat.Csv);
        string file = Path.Combine(first.PublishedDirectory, "manifest.csv");
        if (damage == "extra") File.WriteAllText(Path.Combine(first.PublishedDirectory, "extra.txt"), "extra");
        else if (damage == "missing") File.Delete(file);
        else if (damage == "changed") File.WriteAllText(file, "altered");
        else if (damage == "changedSameLength")
        {
            byte[] bytes = File.ReadAllBytes(file);
            bytes[0] ^= 1;
            File.WriteAllBytes(file, bytes);
        }
        else Directory.CreateDirectory(Path.Combine(first.PublishedDirectory, "unexpected"));
        byte[] modified = File.Exists(file) ? File.ReadAllBytes(file) : null;
        string[] entries = Directory.GetFileSystemEntries(first.PublishedDirectory);
        var retry = roots.Publisher().Publish(id, AnalyticsExportFormat.Csv);
        Assert.That(retry.Status, Is.EqualTo(AnalyticsExportPublicationStatus.IdentityConflict));
        Assert.That(Directory.GetFileSystemEntries(first.PublishedDirectory), Is.EquivalentTo(entries));
        if (modified != null) Assert.That(File.ReadAllBytes(file), Is.EqualTo(modified));
    }

    [Test]
    public void ExportPublication_WriterLockContentionCanBeRetriedWithoutPartialBundle()
    {
        using var roots = new Roots();
        Directory.CreateDirectory(roots.Destination);
        var publisher = roots.Publisher();
        Guid id = Guid.NewGuid();
        string lockPath = Path.Combine(roots.Destination, AnalyticsExportPublisher.WriterLockFileName);
        using (var held = new FileStream(lockPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            var blocked = publisher.Publish(id, AnalyticsExportFormat.Csv);
            Assert.That(blocked.Status, Is.EqualTo(AnalyticsExportPublicationStatus.StorageUnavailable));
            Assert.That(blocked.PublishedDirectory, Is.Null);
            Assert.That(Directory.GetDirectories(roots.Destination), Is.Empty);
        }
        AssertBundle(publisher.Publish(id, AnalyticsExportFormat.Csv), roots, id, 0, AnalyticsExportFormat.Csv);
        Assert.That(File.Exists(lockPath), Is.True);
    }

    [Test]
    public void ExportPublication_OtherStagingDirectoryIsNotPublishedOrDeleted()
    {
        using var roots = new Roots();
        Guid id = Guid.NewGuid();
        string stale = Path.Combine(roots.Destination, "." + id.ToString("N") + "." + Guid.NewGuid().ToString("N") + ".tmp");
        Directory.CreateDirectory(stale);
        File.WriteAllText(Path.Combine(stale, "manifest.csv"), "stale");
        var result = roots.Publisher().Publish(id, AnalyticsExportFormat.Json);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
        Assert.That(File.Exists(Path.Combine(roots.Bundle(id), "analytics.json")), Is.True);
        Assert.That(File.ReadAllText(Path.Combine(stale, "manifest.csv")), Is.EqualTo("stale"));
        Assert.That(Directory.GetDirectories(roots.Destination), Is.EquivalentTo(new[] { stale, roots.Bundle(id) }));
    }

    [Test]
    public void ExportPublication_GameplayObserverCannotPublish()
    {
        using var roots = new Roots();
        var c = CreateMatch();
        var publisher = roots.Publisher();
        Guid id = Guid.NewGuid();
        AnalyticsExportPublicationResult result = null;
        var callback = new Callback(e =>
        {
            if (e.EventType == GameplayEventType.MatchStarted)
                result = publisher.Publish(id, AnalyticsExportFormat.Json);
        });
        Assert.That(c.RegisterGameplayObserver(callback), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(result, Is.Not.Null);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportPublicationStatus.DeferredDuringGameplayPublication));
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertBundle(publisher.Publish(id, AnalyticsExportFormat.Json), roots, id, 0, AnalyticsExportFormat.Json);
    }

    [Test]
    public void ExportPublication_ConcurrentCooperatingWritersPublishOnlyOnce()
    {
        using var roots = new Roots();
        Guid id = Guid.NewGuid();
        var one = roots.Publisher();
        var two = roots.Publisher();
        var first = Task.Run(() => one.Publish(id, AnalyticsExportFormat.Csv));
        var second = Task.Run(() => two.Publish(id, AnalyticsExportFormat.Csv));
        Task.WaitAll(first, second);
        Assert.That(new[] { first.Result.Status, second.Result.Status }, Is.EquivalentTo(new[] {
            AnalyticsExportPublicationStatus.Published, AnalyticsExportPublicationStatus.AlreadyPublished }));
        AssertBundle(first.Result, roots, id, 0, AnalyticsExportFormat.Csv);
        AssertBundle(second.Result, roots, id, 0, AnalyticsExportFormat.Csv);
    }
}
