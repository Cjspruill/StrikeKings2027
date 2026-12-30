using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsStorageAcceptanceTests : MatchFoundationIntegrationFixture
{
    private sealed class Root : IDisposable
    {
        public string PathName { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-Storage-Acceptance-" + Guid.NewGuid().ToString("N"));
        public AnalyticsLocalStorage Store { get; }

        public Root(AnalyticsSettings settings = null)
        {
            Store = new AnalyticsLocalStorage(PathName, settings ?? Enabled());
        }

        public void Dispose()
        {
            if (Directory.Exists(PathName)) Directory.Delete(PathName, true);
            else if (File.Exists(PathName)) File.Delete(PathName);
        }

        public string RecordPath(string category, Guid id) =>
            Path.Combine(PathName, category, id.ToString("N") + ".json");
    }

    private sealed class Callback : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> callback;
        public Callback(Action<GameplayEvent> callback) { this.callback = callback; }
        public void OnGameplayEvent(GameplayEvent entry) => callback(entry);
    }

    private static AnalyticsSettings Enabled() => new AnalyticsSettings(
        collectionEnabled: true, localPersistenceEnabled: true);

    private static void AttachStart(MatchController c, AnalyticsRecorder r)
    {
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
    }

    private static void EnterAttack(MatchController c)
    {
        int player = c.ActivePlayer.PlayerId;
        Assert.That(c.ResolveBeginDraw(player).Success, Is.True);
        Assert.That(c.CompleteEnergyPhase(player).Success, Is.True);
    }

    private static void AssertStored(Root root, AnalyticsRecorder r, AnalyticsStoredCaptureKind kind)
    {
        var closure = r.CaptureClosure;
        Assert.That(closure, Is.Not.Null);
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
        var reader = new AnalyticsRecordDiscovery(new AnalyticsLocalStorage(root.PathName, new AnalyticsSettings()));
        Assert.That(reader.Load(closure.MatchId, out var loaded), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(loaded.Kind, Is.EqualTo(kind));
        Assert.That(loaded.Capture.LastSequenceNumber, Is.EqualTo(closure.LastSequenceNumber));
        Assert.That(loaded.Capture.LastFullyProcessedSequence, Is.EqualTo(closure.LastFullyProcessedSequence));
        Assert.That(loaded.Capture.Reason, Is.EqualTo(closure.Reason));
        Assert.That(AnalyticsStorageCodec.TrySerialize(Enabled(), closure, out var original), Is.True);
        Assert.That(AnalyticsStorageCodec.TrySerialize(Enabled(), loaded.Capture, out var restored), Is.True);
        Assert.That(restored, Is.EqualTo(original));
        var report = reader.Discover();
        Assert.That(report.IsComplete, Is.True);
        Assert.That(report.Issues, Is.Empty);
        Assert.That(report.Records.Select(x => x.MatchId), Is.EqualTo(new[] { closure.MatchId }));
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.AlreadyStored));
        Assert.That(Directory.GetFiles(root.PathName, "*.json", SearchOption.AllDirectories).Length, Is.EqualTo(1));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void StorageAcceptance_CompletedCaptureSurvivesHostCleanupAndReadback(int winner)
    {
        using var root = new Root();
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = new AnalyticsRecorder(Enabled());
        AttachStart(c, r);
        EnterAttack(c);
        var loser = winner == 0 ? c.PlayerTwo : c.PlayerOne;
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        var frozen = r.CaptureClosure;
        Assert.That(Directory.Exists(root.PathName), Is.False);
        Assert.That(r.TryCleanupCapture(), Is.True);
        Assert.That(r.CaptureClosure, Is.SameAs(frozen));
        AssertStored(root, r, AnalyticsStoredCaptureKind.Completed);
        Assert.That(root.Store.Load(frozen.MatchId, out var record), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(record.CompletedRecord.Outcome.WinnerPlayerIndex, Is.EqualTo(winner));
        Assert.That(record.Capture.EventTally.GetCount(GameplayEventType.MatchCompleted), Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void StorageAcceptance_AbortPreservesTerminalWithoutInventingVictory(bool initializationAbort)
    {
        using var root = new Root();
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(Enabled());
        Assert.That(r.TryAttach(c), Is.True);
        if (initializationAbort) Assert.That(c.Match.TryBeginInitialization(), Is.True);
        else Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertStored(root, r, AnalyticsStoredCaptureKind.Aborted);
        Assert.That(root.Store.Load(c.MatchId, out var record), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(record.CompletedRecord, Is.Null);
        Assert.That(record.Capture.FinalizedMatch.Outcome, Is.Null);
        Assert.That(record.Capture.StartInfo == null, Is.EqualTo(initializationAbort));
        Assert.That(r.TryCleanupCapture(), Is.True);
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.AlreadyStored));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void StorageAcceptance_ExplicitDetachOrRecorderDisposePersistsPartialOnly(bool dispose)
    {
        using var root = new Root();
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(Enabled());
        AttachStart(c, r);
        EnterAttack(c);
        if (dispose) r.Dispose();
        else Assert.That(r.TryDetach(), Is.True);
        var frozen = r.CaptureClosure;
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.CaptureClosure, Is.SameAs(frozen));
        AssertStored(root, r, AnalyticsStoredCaptureKind.Partial);
        Assert.That(frozen.Reason, Is.EqualTo(dispose
            ? AnalyticsCaptureCloseReason.RecorderDisposed : AnalyticsCaptureCloseReason.Detached));
        Assert.That(frozen.HasTerminalEvent, Is.False);
    }

    [Test]
    public void StorageAcceptance_InterruptedStreamFrozenPrefixIsPersisted()
    {
        using var root = new Root();
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(Enabled());
        AttachStart(c, r);
        long accepted = r.AcceptedEventCount;
        Assert.That(c.UnregisterGameplayObserver(r), Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(r.TryCleanupCapture(), Is.True);
        Assert.That(r.CaptureClosure.Reason, Is.EqualTo(AnalyticsCaptureCloseReason.InterruptedEventStream));
        Assert.That(r.CaptureClosure.LastSequenceNumber, Is.EqualTo(accepted));
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertStored(root, r, AnalyticsStoredCaptureKind.Partial);
    }

    [Test]
    public void StorageAcceptance_ProcessingFaultPreservesLastFullyProcessedSequence()
    {
        using var root = new Root();
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(Enabled());
        AttachStart(c, r);
        long fullyProcessed = r.AcceptedEventCount;
        // Same fault injection as the accepted Phase 11.4.9 audit.
        var field = typeof(AnalyticsRecorder).GetField("eventTallyAccumulator",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        field.SetValue(r, null);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(r.HasCaptureProcessingFault, Is.True);
        Assert.That(r.TryCleanupCapture(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.CaptureClosure.HasProcessingFault, Is.True);
        Assert.That(r.CaptureClosure.LastFullyProcessedSequence, Is.EqualTo(fullyProcessed));
        AssertStored(root, r, AnalyticsStoredCaptureKind.Partial);
    }

    [TestCase(true, true, true, true, AnalyticsSaveResult.Saved)]
    [TestCase(true, false, true, true, AnalyticsSaveResult.Disabled)]
    [TestCase(true, true, true, false, AnalyticsSaveResult.Disabled)]
    [TestCase(true, true, false, true, AnalyticsSaveResult.Disabled)]
    [TestCase(false, true, true, true, AnalyticsSaveResult.Disabled)]
    public void StorageAcceptance_RecorderAndDestinationBothRequirePermission(
        bool sourceCollection, bool sourcePersistence, bool targetCollection, bool targetPersistence,
        AnalyticsSaveResult expected)
    {
        using var root = new Root(new AnalyticsSettings(targetCollection, targetPersistence,
            localExportEnabled: true));
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(sourceCollection, sourcePersistence,
            localExportEnabled: true));
        Assert.That(r.TryAttach(c), Is.EqualTo(sourceCollection));
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(expected));
        Assert.That(Directory.Exists(root.PathName), Is.EqualTo(expected == AnalyticsSaveResult.Saved));
    }

    [Test]
    public void StorageAcceptance_UnattachedAndActiveRecorderCannotBePersistedOrClosedByHost()
    {
        using var root = new Root();
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(Enabled());
        Assert.That(root.Store.SaveRecorderCapture(null), Is.EqualTo(AnalyticsSaveResult.InvalidCapture));
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.CaptureNotClosed));
        AttachStart(c, r);
        long count = c.GameplayEventCount;
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.CaptureNotClosed));
        Assert.That(r.IsAttached, Is.True);
        Assert.That(r.CaptureClosure, Is.Null);
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
        Assert.That(Directory.Exists(root.PathName), Is.False);
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertStored(root, r, AnalyticsStoredCaptureKind.Aborted);
    }

    [Test]
    public void StorageAcceptance_MatchTerminalCallbackCannotPerformDiskIO()
    {
        using var root = new Root();
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(Enabled());
        AttachStart(c, r);
        bool callbackSeen = false;
        bool recorderClosed = false;
        bool rootExistedDuring = true;
        AnalyticsSaveResult hostSave = default;
        AnalyticsSaveResult directSave = default;
        AnalyticsLoadResult directLoad = default;
        AnalyticsLoadResult discoveryLoad = default;
        AnalyticsStoredCapture loaded = null;
        AnalyticsDiscoveryReport report = null;
        var discovery = new AnalyticsRecordDiscovery(root.Store);
        var callback = new Callback(entry =>
        {
            if (entry.EventType != GameplayEventType.MatchAborted) return;
            callbackSeen = true;
            recorderClosed = r.CaptureClosure != null;
            hostSave = root.Store.SaveRecorderCapture(r);
            directSave = root.Store.Save(r.CaptureClosure);
            directLoad = root.Store.Load(c.MatchId, out loaded);
            discoveryLoad = discovery.Load(c.MatchId, out _);
            report = discovery.Discover();
            rootExistedDuring = Directory.Exists(root.PathName);
        });
        Assert.That(c.RegisterGameplayObserver(callback), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(callbackSeen, Is.True);
        // Observer ordering is not a storage prerequisite: guard blocks all
        // calls even if the capture has not yet been sealed.
        Assert.That(hostSave, Is.EqualTo(AnalyticsSaveResult.DeferredDuringGameplayPublication));
        Assert.That(directSave, Is.EqualTo(AnalyticsSaveResult.DeferredDuringGameplayPublication));
        Assert.That(directLoad, Is.EqualTo(AnalyticsLoadResult.DeferredDuringGameplayPublication));
        Assert.That(discoveryLoad, Is.EqualTo(AnalyticsLoadResult.DeferredDuringGameplayPublication));
        Assert.That(loaded, Is.Null);
        Assert.That(report, Is.Not.Null, recorderClosed ? "Closed callback" : "Pre-closure callback");
        Assert.That(report.IsComplete, Is.False);
        Assert.That(report.Issues.Single().Kind, Is.EqualTo(AnalyticsDiscoveryIssueKind.DeferredDuringGameplayPublication));
        Assert.That(rootExistedDuring, Is.False);
        Assert.That(Directory.Exists(root.PathName), Is.False);
        AssertStored(root, r, AnalyticsStoredCaptureKind.Aborted);
    }

    [Test]
    public void StorageAcceptance_CrossMatchPublicationCannotPersistPreviouslyClosedCapture()
    {
        using var root = new Root();
        var first = CreateMatch();
        var second = CreateMatch();
        using var r = new AnalyticsRecorder(Enabled());
        AttachStart(first, r);
        Assert.That(first.AbortMatch().Success, Is.True);
        AnalyticsSaveResult result = default;
        bool seen = false;
        var callback = new Callback(entry =>
        {
            if (entry.EventType != GameplayEventType.MatchStarted) return;
            seen = true;
            result = root.Store.SaveRecorderCapture(r);
        });
        Assert.That(second.RegisterGameplayObserver(callback), Is.True);
        Assert.That(second.InitializeMatch().Success, Is.True);
        Assert.That(seen, Is.True);
        Assert.That(result, Is.EqualTo(AnalyticsSaveResult.DeferredDuringGameplayPublication));
        Assert.That(Directory.Exists(root.PathName), Is.False);
        Assert.That(second.AbortMatch().Success, Is.True);
        AssertStored(root, r, AnalyticsStoredCaptureKind.Aborted);
    }

    [Test]
    public void StorageAcceptance_FailedFilesystemWriteDoesNotConsumeFrozenCaptureAndRetryWorks()
    {
        using var root = new Root();
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(Enabled());
        AttachStart(c, r);
        Assert.That(r.TryDetach(), Is.True);
        var frozen = r.CaptureClosure;
        long events = c.GameplayEventCount;
        var status = c.Status;
        File.WriteAllText(root.PathName, "blocked");
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.StorageUnavailable));
        Assert.That(r.CaptureClosure, Is.SameAs(frozen));
        Assert.That(c.GameplayEventCount, Is.EqualTo(events));
        Assert.That(c.Status, Is.EqualTo(status));
        File.Delete(root.PathName);
        AssertStored(root, r, AnalyticsStoredCaptureKind.Partial);
        Assert.That(c.AbortMatch().Success, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void StorageAcceptance_AliasIdentityCannotBeOverwrittenOrHidden(bool canonicalAlsoExists)
    {
        using var root = new Root();
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(Enabled());
        AttachStart(c, r);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
        string canonical = root.RecordPath(AnalyticsLocalStorage.AbortedDirectory, c.MatchId);
        string alias = Path.Combine(Path.GetDirectoryName(canonical), c.MatchId.ToString("D") + ".json");
        if (canonicalAlsoExists) File.Copy(canonical, alias);
        else File.Move(canonical, alias);
        byte[] aliasBytes = File.ReadAllBytes(alias);
        var expectedLoad = canonicalAlsoExists ? AnalyticsLoadResult.IdentityConflict : AnalyticsLoadResult.InvalidRecord;
        var expectedSave = canonicalAlsoExists ? AnalyticsSaveResult.IdentityConflict : AnalyticsSaveResult.InvalidExistingRecord;
        Assert.That(root.Store.Load(c.MatchId, out var loaded), Is.EqualTo(expectedLoad));
        Assert.That(loaded, Is.Null);
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(expectedSave));
        var discovery = new AnalyticsRecordDiscovery(root.Store);
        Assert.That(discovery.Load(c.MatchId, out _), Is.EqualTo(expectedLoad));
        Assert.That(discovery.Discover().Records, Is.Empty);
        Assert.That(File.ReadAllBytes(alias), Is.EqualTo(aliasBytes));
        Assert.That(File.Exists(canonical), Is.EqualTo(canonicalAlsoExists));
    }

    [TestCase("processing-fault")]
    [TestCase("unprocessed-terminal")]
    [TestCase("closed-time")]
    [TestCase("missing-victory-reason")]
    public void StorageAcceptance_ContradictoryTerminalWireEvidenceRejected(string fault)
    {
        using var root = new Root();
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = new AnalyticsRecorder(Enabled());
        AttachStart(c, r);
        EnterAttack(c);
        var damage = c.PlayerTwo.ResourceResolver.TryApplyDamage(c.PlayerTwo.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(c.PlayerTwo, damage).IsMatchCompleted, Is.True);
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
        string path = root.RecordPath(AnalyticsLocalStorage.CompletedDirectory, c.MatchId);
        string original = File.ReadAllText(path);
        string changed;
        switch (fault)
        {
            case "processing-fault":
                changed = original.Replace("\"HasProcessingFault\":false", "\"HasProcessingFault\":true");
                break;
            case "unprocessed-terminal":
                changed = original.Replace("\"LastFullyProcessedSequence\":" + r.CaptureClosure.LastSequenceNumber,
                    "\"LastFullyProcessedSequence\":" + (r.CaptureClosure.LastSequenceNumber - 1));
                break;
            case "closed-time":
                string oldDate = r.CaptureClosure.CaptureClosedAtUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
                changed = original.Replace("\"CaptureClosedAtUtc\":\"" + oldDate + "\"",
                    "\"CaptureClosedAtUtc\":\"2000-01-01T00:00:00.0000000+00:00\"");
                break;
            default:
                changed = original.Replace("\"VictoryReason\":\"DurabilityDepleted\"", "\"VictoryReason\":\"None\"");
                break;
        }
        Assert.That(changed, Is.Not.EqualTo(original));
        Assert.That(AnalyticsStorageCodec.TryDeserialize(changed, out _), Is.False);
        File.WriteAllText(path, changed);
        Assert.That(root.Store.Load(c.MatchId, out var invalid), Is.EqualTo(AnalyticsLoadResult.InvalidRecord));
        Assert.That(invalid, Is.Null);
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.InvalidExistingRecord));
        Assert.That(File.ReadAllText(path), Is.EqualTo(changed));
    }

    [Test]
    public void StorageAcceptance_CorruptExistingRecordRetainsBytesAndRecorderRemainsUsable()
    {
        using var root = new Root();
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(Enabled());
        AttachStart(c, r);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
        string path = root.RecordPath(AnalyticsLocalStorage.AbortedDirectory, c.MatchId);
        File.WriteAllText(path, "{broken");
        byte[] original = File.ReadAllBytes(path);
        var frozen = r.CaptureClosure;
        Assert.That(root.Store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.InvalidExistingRecord));
        Assert.That(root.Store.Load(c.MatchId, out _), Is.EqualTo(AnalyticsLoadResult.InvalidRecord));
        Assert.That(new AnalyticsRecordDiscovery(root.Store).Discover().Issues.Single().Kind,
            Is.EqualTo(AnalyticsDiscoveryIssueKind.InvalidOrUnsupportedRecord));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
        Assert.That(r.TryCleanupCapture(), Is.True);
        Assert.That(r.CaptureClosure, Is.SameAs(frozen));
    }
}
