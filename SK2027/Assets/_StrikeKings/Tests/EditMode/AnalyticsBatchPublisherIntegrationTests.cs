using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using UnityEditor;

public class AnalyticsBatchPublisherIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class Root : IDisposable
    {
        internal string PathName { get; } = Path.Combine(Path.GetTempPath(), "SK-Batch-" + Guid.NewGuid().ToString("N"));
        internal string Archive(Guid id) => Path.Combine(PathName, id.ToString("N"));
        public void Dispose()
        {
            if (Directory.Exists(PathName)) Directory.Delete(PathName, true);
            else if (File.Exists(PathName)) File.Delete(PathName);
        }
    }

    private sealed class Callback : IGameplayEventObserver
    {
        internal Action<GameplayEvent> Action;
        public void OnGameplayEvent(GameplayEvent entry) => Action(entry);
    }

    [DataContract]
    private sealed class ManifestProbe
    {
        [DataMember] public int ManifestVersion;
        [DataMember] public string BatchId;
        [DataMember] public string Status;
        [DataMember] public int PlannedCount;
        [DataMember] public int AttemptedCount;
        [DataMember] public int NotAttemptedCount;
        [DataMember] public int SuccessfulCount;
        [DataMember] public int FailedCount;
        [DataMember] public int StoredCaptureCount;
        [DataMember] public int CompletedCaptureCount;
        [DataMember] public int AbortedCaptureCount;
        [DataMember] public bool ReportsIncluded;
        [DataMember] public int BalanceEligibleCount;
        [DataMember] public string BalanceScope;
        [DataMember] public EntryProbe[] Entries;
    }

    [DataContract]
    private sealed class EntryProbe
    {
        [DataMember] public int MatchIndex;
        [DataMember] public string EntryStatus;
        [DataMember] public string RunStatus;
        [DataMember] public string MatchId;
        [DataMember] public string CaptureKind;
        [DataMember] public bool BalanceEligible;
    }

    [DataContract]
    private sealed class RawProbe
    {
        [DataMember] public int RecordCount;
    }

    private static T Read<T>(string path)
    {
        using var stream = File.OpenRead(path);
        return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
    }

    private static ManifestProbe Manifest(string path) =>
        Read<ManifestProbe>(Path.Combine(path, AnalyticsBatchPublisher.ManifestFileName));

    private static AnalyticsSettings Policy(bool collection = true, bool persist = true, bool export = true) =>
        new AnalyticsSettings(collectionEnabled: collection, localPersistenceEnabled: persist, localExportEnabled: export);

    private static AnalyticsBatchPlan Plan(FighterData fighter) => AnalyticsBatchPlan.Create(
        new[] { fighter.FighterId }, new[] { AIDifficulty.Easy }, 1, 123, "batch-game", "batch-rules");

    private MatchSettings Settings(AnalyticsBatchMatchPlan match, FighterData fighter, EffectDefinitionCatalog catalog) =>
        new MatchSettings(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse,
            match.Difficulty, match.Seed, Database, fighter, fighter, MatchSettings.DefaultReactionClaimDurationSeconds, catalog);

    private AnalyticsBatchExecutionSnapshot RunAborted(bool continuation = true, AnalyticsSettings policy = null)
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Abraxas");
        var batch = new AnalyticsBatchCoordinator(Plan(fighter), m => Settings(m, fighter, catalog.Catalog),
            policy ?? Policy(), continuation, maximumTicks: 1);
        return batch.Advance(16);
    }

    private AnalyticsBatchExecutionSnapshot RunCompleted()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = UnityEngine.Object.Instantiate(LoadFighter("Abraxas"));
        try
        {
            var serialized = new SerializedObject(fighter);
            serialized.FindProperty("startingDurability").intValue = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            foreach (var attack in CatalogDefinitions.OfType<AttackCardData>())
            {
                var card = new SerializedObject(attack);
                card.FindProperty("energyCost").intValue = 0;
                card.FindProperty("accuracy").intValue = 0;
                card.FindProperty("damage").intValue = 5;
                card.FindProperty("eligibleTiers").intValue = (int)(AttackTier.Tier1 | AttackTier.Tier2 | AttackTier.Tier3);
                card.FindProperty("finisherType").intValue = (int)FinisherType.None;
                card.ApplyModifiedPropertiesWithoutUndo();
            }
            var batch = new AnalyticsBatchCoordinator(Plan(fighter), m => Settings(m, fighter, catalog.Catalog),
                Policy(), maximumTicks: 5000);
            var snapshot = batch.Advance(16);
            Assert.That(snapshot.AllSucceeded, Is.True, string.Join(", ", snapshot.Entries.Select(e =>
                e.Status + ":" + e.RunResult?.Status + ":" + e.RunResult?.LastHostOutcome)));
            return snapshot;
        }
        finally { UnityEngine.Object.DestroyImmediate(fighter); }
    }

    private AnalyticsBatchExecutionSnapshot EmptyCancelled(AnalyticsSettings policy = null)
    {
        var batch = new AnalyticsBatchCoordinator(Plan(LoadFighter("Bones")), _ => null, policy ?? Policy());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        return batch.Advance(16, cancellation.Token);
    }

    private static AnalyticsLocalStorage CaptureStore(string archive) =>
        new AnalyticsLocalStorage(Path.Combine(archive, AnalyticsBatchPublisher.CapturesDirectory), Policy());

    private static void AssertNoStage(Root root)
    {
        if (!Directory.Exists(root.PathName)) return;
        Assert.That(Directory.GetDirectories(root.PathName).Where(p => p.EndsWith(".tmp", StringComparison.Ordinal)), Is.Empty);
    }

    [Test]
    public void BatchPublication_ActualAbortsRoundTripWithoutInventingVictory()
    {
        using var root = new Root();
        var snapshot = RunAborted();
        var publisher = new AnalyticsBatchPublisher(root.PathName, Policy());
        var result = publisher.Publish(snapshot);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.Published), result.CaptureFailure.ToString());
        Assert.That(result.StoredCaptureCount, Is.EqualTo(2));
        Assert.That(result.BalanceEligibleCount, Is.Zero);
        var manifest = Manifest(result.PublishedDirectory);
        Assert.That(manifest.ManifestVersion, Is.EqualTo(AnalyticsBatchPublisher.CurrentManifestVersion));
        Assert.That(manifest.BatchId, Is.EqualTo(snapshot.BatchId.ToString("N")));
        Assert.That(manifest.AbortedCaptureCount, Is.EqualTo(2));
        Assert.That(manifest.CompletedCaptureCount, Is.Zero);
        Assert.That(manifest.StoredCaptureCount, Is.EqualTo(2));
        Assert.That(manifest.FailedCount, Is.EqualTo(2));
        Assert.That(manifest.ReportsIncluded, Is.False);
        var storage = CaptureStore(result.PublishedDirectory);
        foreach (var row in snapshot.Entries)
        {
            Assert.That(storage.Load(row.AcceptedCapture.MatchId, out var capture), Is.EqualTo(AnalyticsLoadResult.Loaded));
            Assert.That(capture.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Aborted));
            Assert.That(capture.Capture.FinalizedMatch.WinnerPlayerIndex, Is.Null);
            Assert.That(capture.Capture.LastSequenceNumber, Is.EqualTo(row.AcceptedCapture.LastSequenceNumber));
            Assert.That(capture.Capture.Metadata.IsAutomatedPlaytest, Is.True);
        }
        AssertNoStage(root);
    }

    [Test]
    public void BatchPublication_ReportsIncludeRawAbortsButNoBalanceSamples()
    {
        using var root = new Root();
        var snapshot = RunAborted();
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot, true);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.Published),
            result.CaptureFailure + ":" + result.ReportFailure);
        string archive = result.PublishedDirectory;
        Assert.That(Read<RawProbe>(Path.Combine(archive, AnalyticsBatchPublisher.RawJsonDirectory, "analytics.json"))
            .RecordCount, Is.EqualTo(2));
        Assert.That(Directory.GetFiles(Path.Combine(archive, AnalyticsBatchPublisher.RawCsvDirectory)).Length, Is.GreaterThan(0));
        string json = File.ReadAllText(Path.Combine(archive, AnalyticsBatchPublisher.BalanceJsonDirectory, "balance_report.json"));
        StringAssert.Contains("\"MatchedRecordCount\":0", json);
        StringAssert.Contains("\"CompletedCaptureCount\":0", json);
        var csv = File.ReadAllLines(Path.Combine(archive, AnalyticsBatchPublisher.BalanceCsvDirectory, "balance_match_ids.csv"));
        Assert.That(csv.Length, Is.EqualTo(1));
        var entries = File.ReadAllLines(Path.Combine(archive, AnalyticsBatchPublisher.EntriesCsvFileName));
        Assert.That(entries.Length, Is.EqualTo(3));
        Assert.That(Manifest(archive).BalanceScope, Is.EqualTo("SuccessfulPlannedRunsOnly"));
    }

    [Test]
    public void BatchPublication_SuccessfulAndRecoveryVictoryAreSeparatedInBalanceReports()
    {
        using var root = new Root();
        var original = RunCompleted();
        var first = original.Entries[0];
        // Both captures are real authoritative victories; only the second
        // was within the experiment's normal acceptance criteria.
        var failedRun = new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.TickLimitReached, first.Match,
            ticks: first.RunResult.TickCount, recovery: 1, final: MatchStatus.Completed, capture: first.AcceptedCapture);
        var failed = new AnalyticsBatchEntryResult(first.Match, AnalyticsBatchEntryStatus.Failed, failedRun, first.AcceptedCapture);
        var snapshot = new AnalyticsBatchExecutionSnapshot(Guid.NewGuid(), original.Plan,
            AnalyticsBatchExecutionStatus.Completed, new[] { failed, original.Entries[1] }, Policy());
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot, true);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.Published),
            result.CaptureFailure + ":" + result.ReportFailure);
        Assert.That(result.StoredCaptureCount, Is.EqualTo(2));
        Assert.That(result.BalanceEligibleCount, Is.EqualTo(1));
        var manifest = Manifest(result.PublishedDirectory);
        Assert.That(manifest.CompletedCaptureCount, Is.EqualTo(2));
        Assert.That(manifest.SuccessfulCount, Is.EqualTo(1));
        Assert.That(manifest.Entries[0].BalanceEligible, Is.False);
        Assert.That(manifest.Entries[1].BalanceEligible, Is.True);
        string json = File.ReadAllText(Path.Combine(result.PublishedDirectory,
            AnalyticsBatchPublisher.BalanceJsonDirectory, "balance_report.json"));
        StringAssert.Contains("\"MatchedRecordCount\":1", json);
        StringAssert.Contains("\"CompletedCaptureCount\":1", json);
        var lines = File.ReadAllLines(Path.Combine(result.PublishedDirectory,
            AnalyticsBatchPublisher.BalanceCsvDirectory, "balance_match_ids.csv"));
        Assert.That(lines.Length, Is.EqualTo(2));
        StringAssert.Contains(original.Entries[1].AcceptedCapture.MatchId.ToString("N"), lines[1].Replace("-", ""));
        StringAssert.DoesNotContain(first.AcceptedCapture.MatchId.ToString("N"), lines[1].Replace("-", ""));
    }

    [Test]
    public void BatchPublication_StoppedScheduleRetainsUnattemptedPlanRows()
    {
        using var root = new Root();
        var snapshot = RunAborted(false);
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot);
        Assert.That(result.IsPublished, Is.True);
        var manifest = Manifest(result.PublishedDirectory);
        Assert.That(manifest.Status, Is.EqualTo("StoppedOnFailure"));
        Assert.That(manifest.PlannedCount, Is.EqualTo(2));
        Assert.That(manifest.AttemptedCount, Is.EqualTo(1));
        Assert.That(manifest.NotAttemptedCount, Is.EqualTo(1));
        Assert.That(manifest.Entries[1].EntryStatus, Is.EqualTo("NotAttempted"));
        Assert.That(manifest.Entries[1].MatchIndex, Is.EqualTo(1));
        Assert.That(manifest.Entries[1].MatchId, Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BatchPublication_PreCancelledBatchPublishesEmptyLedger(bool reports)
    {
        using var root = new Root();
        var snapshot = EmptyCancelled();
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot, reports);
        Assert.That(result.IsPublished, Is.True, result.ReportFailure.ToString());
        Assert.That(result.StoredCaptureCount, Is.Zero);
        var manifest = Manifest(result.PublishedDirectory);
        Assert.That(manifest.Status, Is.EqualTo("Cancelled"));
        Assert.That(manifest.Entries.All(e => e.EntryStatus == "NotAttempted"), Is.True);
        Assert.That(new AnalyticsRecordDiscovery(CaptureStore(result.PublishedDirectory)).Discover().Records, Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BatchPublication_IdenticalRetryIsIdempotent(bool reports)
    {
        using var root = new Root();
        var snapshot = RunAborted(false);
        var publisher = new AnalyticsBatchPublisher(root.PathName, Policy());
        var first = publisher.Publish(snapshot, reports);
        Assert.That(first.IsPublished, Is.True, first.CaptureFailure + ":" + first.ReportFailure);
        string manifest = File.ReadAllText(Path.Combine(first.PublishedDirectory, AnalyticsBatchPublisher.ManifestFileName));
        var second = publisher.Publish(snapshot, reports);
        Assert.That(second.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.AlreadyPublished));
        Assert.That(second.PublishedDirectory, Is.EqualTo(first.PublishedDirectory));
        Assert.That(File.ReadAllText(Path.Combine(first.PublishedDirectory, AnalyticsBatchPublisher.ManifestFileName)),
            Is.EqualTo(manifest));
        Assert.That(Directory.GetDirectories(root.PathName).Length, Is.EqualTo(1));
        AssertNoStage(root);
    }

    [Test]
    public void BatchPublication_ChangedReportConfigurationCannotOverwriteArchive()
    {
        using var root = new Root();
        var snapshot = EmptyCancelled();
        var publisher = new AnalyticsBatchPublisher(root.PathName, Policy());
        var first = publisher.Publish(snapshot);
        Assert.That(first.IsPublished, Is.True);
        Assert.That(publisher.Publish(snapshot, true).Status, Is.EqualTo(AnalyticsBatchPublicationStatus.IdentityConflict));
        Assert.That(Manifest(first.PublishedDirectory).ReportsIncluded, Is.False);
        Assert.That(File.Exists(Path.Combine(first.PublishedDirectory, AnalyticsBatchPublisher.EntriesCsvFileName)), Is.False);
        AssertNoStage(root);
    }

    [Test]
    public void BatchPublication_TamperedArchiveCannotBeSilentlyReplaced()
    {
        using var root = new Root();
        var snapshot = EmptyCancelled();
        var publisher = new AnalyticsBatchPublisher(root.PathName, Policy());
        var first = publisher.Publish(snapshot);
        Assert.That(first.IsPublished, Is.True);
        var path = Path.Combine(first.PublishedDirectory, AnalyticsBatchPublisher.ManifestFileName);
        File.WriteAllText(path, "tampered");
        Assert.That(publisher.Publish(snapshot).Status, Is.EqualTo(AnalyticsBatchPublicationStatus.IdentityConflict));
        Assert.That(File.ReadAllText(path), Is.EqualTo("tampered"));
    }

    [Test]
    public void BatchPublication_AliasIdentityCannotBeOverwritten()
    {
        using var root = new Root();
        var snapshot = EmptyCancelled();
        Directory.CreateDirectory(Path.Combine(root.PathName, snapshot.BatchId.ToString("D")));
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.IdentityConflict));
        Assert.That(Directory.Exists(root.Archive(snapshot.BatchId)), Is.False);
    }

    [Test]
    public void BatchPublication_SeparateBatchesDoNotMixCohorts()
    {
        using var root = new Root();
        var first = RunAborted(false);
        var second = RunAborted(false);
        var publisher = new AnalyticsBatchPublisher(root.PathName, Policy());
        var a = publisher.Publish(first, true);
        var b = publisher.Publish(second, true);
        Assert.That(a.IsPublished && b.IsPublished, Is.True);
        var other = second.Entries[0].AcceptedCapture.MatchId;
        Assert.That(CaptureStore(a.PublishedDirectory).Load(other, out _), Is.EqualTo(AnalyticsLoadResult.NotFound));
        Assert.That(CaptureStore(b.PublishedDirectory).Load(other, out _), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(Read<RawProbe>(Path.Combine(a.PublishedDirectory, AnalyticsBatchPublisher.RawJsonDirectory, "analytics.json"))
            .RecordCount, Is.EqualTo(1));
    }

    [TestCase(false, true, true)]
    [TestCase(true, false, true)]
    [TestCase(true, true, false)]
    public void BatchPublication_TargetPermissionGateCreatesNoFiles(bool collect, bool persist, bool export)
    {
        using var root = new Root();
        var snapshot = EmptyCancelled();
        var result = new AnalyticsBatchPublisher(root.PathName, Policy(collect, persist, export)).Publish(snapshot, true);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.Disabled));
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [Test]
    public void BatchPublication_OriginalCollectionWithoutPersistenceCannotBeEscalated()
    {
        using var root = new Root();
        var snapshot = RunAborted(false, Policy(persist: false));
        Assert.That(snapshot.AcceptedCaptureCount, Is.EqualTo(1));
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.Disabled));
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [Test]
    public void BatchPublication_ExportDisabledStillAllowsInternalPersistence()
    {
        using var root = new Root();
        var snapshot = EmptyCancelled();
        var result = new AnalyticsBatchPublisher(root.PathName, Policy(export: false)).Publish(snapshot);
        Assert.That(result.IsPublished, Is.True);
        Assert.That(Manifest(result.PublishedDirectory).ReportsIncluded, Is.False);
        Assert.That(File.Exists(Path.Combine(result.PublishedDirectory, AnalyticsBatchPublisher.EntriesCsvFileName)), Is.False);
    }

    [TestCase(AnalyticsBatchExecutionStatus.Ready)]
    [TestCase(AnalyticsBatchExecutionStatus.Paused)]
    [TestCase(AnalyticsBatchExecutionStatus.CleanupPending)]
    public void BatchPublication_NonterminalSnapshotCannotBePersisted(AnalyticsBatchExecutionStatus status)
    {
        using var root = new Root();
        var snapshot = new AnalyticsBatchExecutionSnapshot(Guid.NewGuid(), Plan(LoadFighter("Bones")),
            status, Array.Empty<AnalyticsBatchEntryResult>(), Policy());
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.BatchNotTerminal));
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [Test]
    public void BatchPublication_ObserverCannotPublishEvenAnExistingTerminalSnapshot()
    {
        using var root = new Root();
        var snapshot = EmptyCancelled();
        var publisher = new AnalyticsBatchPublisher(root.PathName, Policy());
        var controller = CreateMatch();
        AnalyticsBatchPublicationResult result = null;
        Assert.That(controller.RegisterGameplayObserver(new Callback { Action = e =>
        {
            if (e.EventType == GameplayEventType.MatchStarted) result = publisher.Publish(snapshot, true);
        }}), Is.True);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.DeferredDuringGameplayPublication));
        Assert.That(Directory.Exists(root.PathName), Is.False);
        Assert.That(controller.AbortMatch().Success, Is.True);
    }

    [Test]
    public void BatchPublication_BlockedRootReturnsFailureWithoutMutatingSnapshot()
    {
        using var root = new Root();
        File.WriteAllText(root.PathName, "blocked");
        var snapshot = EmptyCancelled();
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.StorageUnavailable));
        Assert.That(File.ReadAllText(root.PathName), Is.EqualTo("blocked"));
        Assert.That(snapshot.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Cancelled));
    }

    [Test]
    public void BatchPublication_RejectedCaptureRollsBackEntireArchive()
    {
        using var root = new Root();
        var original = RunAborted();
        var entry = original.Plan.Matches[1];
        var malformed = new AnalyticsCaptureClosure(Guid.NewGuid(), entry.Seed, AnalyticsCaptureCloseReason.Detached,
            -1, 0, false, 0, 0, false, false, DateTimeOffset.UtcNow, null, null, null, null,
            null, null, null, null, null, null, null);
        var run = new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.InitializationFailed, entry, capture: malformed);
        var row = new AnalyticsBatchEntryResult(entry, AnalyticsBatchEntryStatus.Failed, run, malformed);
        var snapshot = new AnalyticsBatchExecutionSnapshot(Guid.NewGuid(), original.Plan,
            AnalyticsBatchExecutionStatus.Completed, new[] { original.Entries[0], row }, Policy());
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.CaptureRejected));
        Assert.That(result.RejectedMatchIndex, Is.EqualTo(1));
        Assert.That(result.CaptureFailure, Is.EqualTo(AnalyticsSaveResult.InvalidCapture));
        Assert.That(Directory.Exists(root.Archive(snapshot.BatchId)), Is.False);
        AssertNoStage(root);
    }

    [Test]
    public void BatchPublication_ValidPrestartPartialIsStoredButNotBalanceEvidence()
    {
        using var root = new Root();
        var plan = Plan(LoadFighter("Bones"));
        var entry = plan.Matches[0];
        // Valid observed prefix with no startup or terminal evidence.
        var capture = new AnalyticsCaptureClosure(Guid.NewGuid(), entry.Seed, AnalyticsCaptureCloseReason.Detached,
            0, 0, false, 0, 0, false, false, DateTimeOffset.UtcNow, null, null, null, null,
            null, null, null, null, null, null, null);
        var run = new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.InitializationFailed, entry, capture: capture);
        var row = new AnalyticsBatchEntryResult(entry, AnalyticsBatchEntryStatus.Failed, run, capture);
        var snapshot = new AnalyticsBatchExecutionSnapshot(Guid.NewGuid(), plan,
            AnalyticsBatchExecutionStatus.StoppedOnFailure, new[] { row }, Policy());
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot, true);
        Assert.That(result.IsPublished, Is.True, result.CaptureFailure + ":" + result.ReportFailure);
        Assert.That(result.BalanceEligibleCount, Is.Zero);
        Assert.That(CaptureStore(result.PublishedDirectory).Load(capture.MatchId, out var decoded),
            Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(decoded.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Partial));
        Assert.That(decoded.Capture.HasStarted, Is.False);
        Assert.That(decoded.Capture.FinalizedMatch, Is.Null);
        Assert.That(Manifest(result.PublishedDirectory).Entries[0].CaptureKind, Is.EqualTo("Partial"));
    }

    [Test]
    public void BatchPublication_RejectsOutOfOrderSnapshot()
    {
        using var root = new Root();
        var original = RunAborted();
        var snapshot = new AnalyticsBatchExecutionSnapshot(Guid.NewGuid(), original.Plan,
            AnalyticsBatchExecutionStatus.Completed, original.Entries.Reverse(), Policy());
        Assert.That(new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot).Status,
            Is.EqualTo(AnalyticsBatchPublicationStatus.InvalidSnapshot));
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [Test]
    public void BatchPublication_ExactIdFilterIsNotEquivalentToUnrestricted()
    {
        using var root = new Root();
        var snapshot = RunAborted();
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(snapshot);
        Assert.That(result.IsPublished, Is.True);
        var discovery = new AnalyticsRecordDiscovery(CaptureStore(result.PublishedDirectory));
        var ids = new[] { snapshot.Entries[0].AcceptedCapture.MatchId };
        var query = AnalyticsRecordQuery.ForMatchIds(ids);
        ids[0] = Guid.NewGuid();
        Assert.That(discovery.Discover(query).Records.Single().MatchId,
            Is.EqualTo(snapshot.Entries[0].AcceptedCapture.MatchId));
        Assert.That(discovery.Discover(AnalyticsRecordQuery.ForMatchIds(Array.Empty<Guid>())).Records, Is.Empty);
        Assert.That(discovery.Discover().Records.Count, Is.EqualTo(2));
    }
}
