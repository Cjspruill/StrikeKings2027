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

public class AnalyticsBatchAcceptanceIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsSettings Policy(bool export = true) => new AnalyticsSettings(
        collectionEnabled: true, localPersistenceEnabled: true, localExportEnabled: export);

    private static AnalyticsBatchPlan Plan(FighterData fighter, AIDifficulty difficulty = AIDifficulty.Easy)
        => AnalyticsBatchPlan.Create(new[] { fighter.FighterId }, new[] { difficulty }, 1, 123, "acceptance-game", "acceptance-rules");

    private MatchSettings Settings(AnalyticsBatchMatchPlan entry, FighterData first, FighterData second,
        EffectDefinitionCatalog catalog, CardDatabase database = null) => new MatchSettings(
        MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse, entry.Difficulty, entry.Seed,
        database ?? Database, first, second, MatchSettings.DefaultReactionClaimDurationSeconds, catalog);

    private sealed class Root : IDisposable
    {
        internal string PathName { get; } = Path.Combine(Path.GetTempPath(), "SK-Batch-Acceptance-" + Guid.NewGuid().ToString("N"));
        public void Dispose() { if (Directory.Exists(PathName)) Directory.Delete(PathName, true); }
    }

    [DataContract]
    private sealed class ManifestProbe
    {
        [DataMember] public int ManifestVersion;
        [DataMember] public bool ContinueOnFailure;
        [DataMember] public int MaximumTicksPerMatch;
        [DataMember] public int MaximumStallTicks;
        [DataMember] public double SyntheticTickSeconds;
        [DataMember] public int MaximumRecoveryTicksPerAttempt;
        [DataMember] public float ReactionClaimDurationSeconds;
        [DataMember] public int AttemptedCount;
        [DataMember] public int SuccessfulCount;
        [DataMember] public int FailedCount;
        [DataMember] public int BalanceEligibleCount;
    }

    private static ManifestProbe ReadManifest(string archive)
    {
        using var stream = File.OpenRead(Path.Combine(archive, AnalyticsBatchPublisher.ManifestFileName));
        return (ManifestProbe)new DataContractJsonSerializer(typeof(ManifestProbe)).ReadObject(stream);
    }

    private void ConfigureFixtureAttacks()
    {
        foreach (var attack in CatalogDefinitions.OfType<AttackCardData>())
        {
            var serialized = new SerializedObject(attack);
            serialized.FindProperty("energyCost").intValue = 0;
            serialized.FindProperty("accuracy").intValue = 0;
            serialized.FindProperty("damage").intValue = 5;
            serialized.FindProperty("eligibleTiers").intValue = (int)(AttackTier.Tier1 | AttackTier.Tier2 | AttackTier.Tier3);
            serialized.FindProperty("finisherType").intValue = (int)FinisherType.None;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    [TestCase(AIDifficulty.Easy)]
    [TestCase(AIDifficulty.Medium)]
    [TestCase(AIDifficulty.Hard)]
    public void BatchAcceptance_ChunkSizeDoesNotChangeDeterministicActualPrefix(AIDifficulty difficulty)
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Abraxas");
        ConfigureFixtureAttacks();
        var plan = Plan(fighter, difficulty);
        var one = new AnalyticsBatchCoordinator(plan, entry => Settings(entry, fighter, fighter, catalog.Catalog),
            Policy(), continueOnFailure: true, maximumTicks: 8);
        var two = new AnalyticsBatchCoordinator(plan, entry => Settings(entry, fighter, fighter, catalog.Catalog),
            Policy(), continueOnFailure: true, maximumTicks: 8);
        var all = one.Advance(16);
        var prefix = two.Advance();
        Assert.That(prefix.AttemptedCount, Is.EqualTo(1));
        var chunked = two.Advance();
        Assert.That(all.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Completed));
        Assert.That(chunked.Status, Is.EqualTo(all.Status));
        Assert.That(chunked.AttemptedCount, Is.EqualTo(2));
        for (int i = 0; i < plan.MatchCount; i++)
        {
            var a = all.Entries[i];
            var b = chunked.Entries[i];
            Assert.That(b.Status, Is.EqualTo(a.Status));
            Assert.That(b.RunResult.TickCount, Is.EqualTo(a.RunResult.TickCount));
            Assert.That(b.RunResult.RecoveryTickCount, Is.EqualTo(a.RunResult.RecoveryTickCount));
            Assert.That(b.RunResult.AICommandCount, Is.EqualTo(a.RunResult.AICommandCount));
            Assert.That(b.RunResult.SyntheticElapsedSeconds, Is.EqualTo(a.RunResult.SyntheticElapsedSeconds));
            Assert.That(a.AcceptedCapture, Is.Not.Null, a.RunResult.Status.ToString());
            Assert.That(b.AcceptedCapture, Is.Not.Null, b.RunResult.Status.ToString());
            Assert.That(b.AcceptedCapture.MatchId, Is.Not.EqualTo(a.AcceptedCapture.MatchId));
            Assert.That(a.AcceptedCapture.FinalizedMatch, Is.Not.Null);
            Assert.That(b.AcceptedCapture.FinalizedMatch, Is.Not.Null);
            Assert.That(b.AcceptedCapture.FinalizedMatch.Status, Is.EqualTo(a.AcceptedCapture.FinalizedMatch.Status));
            Assert.That(b.AcceptedCapture.FinalizedMatch.WinnerPlayerIndex, Is.EqualTo(a.AcceptedCapture.FinalizedMatch.WinnerPlayerIndex));
            Assert.That(b.AcceptedCapture.LastSequenceNumber, Is.EqualTo(a.AcceptedCapture.LastSequenceNumber));
            foreach (GameplayEventType type in Enum.GetValues(typeof(GameplayEventType)))
                Assert.That(b.AcceptedCapture.EventTally.GetCount(type), Is.EqualTo(a.AcceptedCapture.EventTally.GetCount(type)), type.ToString());
        }
    }

    [Test]
    public void BatchAcceptance_ActualCompleteRunPersistsAndReportsBothOpeningSeats()
    {
        using var root = new Root();
        using var catalog = new EffectCatalogTestFixture();
        var fighter = UnityEngine.Object.Instantiate(LoadFighter("Abraxas"));
        try
        {
            var serialized = new SerializedObject(fighter);
            serialized.FindProperty("startingDurability").intValue = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            ConfigureFixtureAttacks();
            var plan = Plan(fighter);
            var batch = new AnalyticsBatchCoordinator(plan, entry => Settings(entry, fighter, fighter, catalog.Catalog),
                Policy(), maximumTicks: 5000);
            var finished = batch.Advance(16);
            Assert.That(finished.AllSucceeded, Is.True, string.Join(", ", finished.Entries.Select(e =>
                e.Match.MatchIndex + ":" + e.Status + ":" + e.RunResult?.Status)));
            var publisher = new AnalyticsBatchPublisher(root.PathName, Policy());
            var result = publisher.Publish(finished, true);
            Assert.That(result.IsPublished, Is.True, result.CaptureFailure + ":" + result.ReportFailure);
            Assert.That(result.BalanceEligibleCount, Is.EqualTo(2));
            Assert.That(result.StoredCaptureCount, Is.EqualTo(2));
            var manifest = ReadManifest(result.PublishedDirectory);
            Assert.That(manifest.SuccessfulCount, Is.EqualTo(2));
            Assert.That(manifest.BalanceEligibleCount, Is.EqualTo(2));
            Assert.That(manifest.FailedCount, Is.Zero);
            var storage = new AnalyticsLocalStorage(Path.Combine(result.PublishedDirectory, AnalyticsBatchPublisher.CapturesDirectory), Policy());
            var report = new AnalyticsRecordDiscovery(storage).Discover();
            Assert.That(report.Records.Count, Is.EqualTo(2));
            Assert.That(report.Records.Select(r => r.Capture.StartInfo.OpeningPlayerIndex), Is.EquivalentTo(new[] { 0, 1 }));
            foreach (var record in report.Records)
            {
                Assert.That(record.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Completed));
                Assert.That(record.CompletedRecord, Is.Not.Null);
                Assert.That(record.Capture.Metadata.IsAutomatedPlaytest, Is.True);
                Assert.That(record.Capture.FinalizedMatch.WinnerPlayerIndex.HasValue, Is.True);
            }
            var balanceCsv = File.ReadAllLines(Path.Combine(result.PublishedDirectory,
                AnalyticsBatchPublisher.BalanceCsvDirectory, "balance_match_ids.csv"));
            Assert.That(balanceCsv.Length, Is.EqualTo(3));
            Assert.That(publisher.Publish(finished, true).Status, Is.EqualTo(AnalyticsBatchPublicationStatus.AlreadyPublished));
            Assert.That(batch.LastSnapshot, Is.SameAs(finished));
        }
        finally { UnityEngine.Object.DestroyImmediate(fighter); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BatchAcceptance_ManifestCarriesExecutionPolicyEvenWithoutAttemptedMatches(bool continuation)
    {
        using var root = new Root();
        var batch = new AnalyticsBatchCoordinator(Plan(LoadFighter("Bones")), _ => null, Policy(),
            continueOnFailure: continuation, maximumTicks: 17, maximumStallTicks: 9);
        var initial = batch.LastSnapshot;
        Assert.That(initial.MaximumTicksPerMatch, Is.EqualTo(17));
        Assert.That(initial.MaximumStallTicks, Is.EqualTo(9));
        Assert.That(initial.ContinueOnFailure, Is.EqualTo(continuation));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var terminal = batch.Advance(16, cancellation.Token);
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(terminal);
        Assert.That(result.IsPublished, Is.True);
        var manifest = ReadManifest(result.PublishedDirectory);
        Assert.That(manifest.ManifestVersion, Is.EqualTo(2));
        Assert.That(manifest.MaximumTicksPerMatch, Is.EqualTo(17));
        Assert.That(manifest.MaximumStallTicks, Is.EqualTo(9));
        Assert.That(manifest.ContinueOnFailure, Is.EqualTo(continuation));
        Assert.That(manifest.AttemptedCount, Is.Zero);
        Assert.That(manifest.SyntheticTickSeconds, Is.EqualTo(AnalyticsBatchMatchRunner.SyntheticTickSeconds));
        Assert.That(manifest.MaximumRecoveryTicksPerAttempt, Is.EqualTo(AnalyticsBatchMatchRunner.MaximumRecoveryTicksPerAttempt));
        Assert.That(manifest.ReactionClaimDurationSeconds, Is.EqualTo(MatchSettings.DefaultReactionClaimDurationSeconds));
    }

    [TestCase("fighter")]
    [TestCase("catalog")]
    [TestCase("database")]
    public void BatchAcceptance_ChangedDefinitionReferencesDoNotStartSecondMatch(string changed)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var otherCatalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Bones");
        var otherFighter = UnityEngine.Object.Instantiate(fighter);
        var otherDatabase = UnityEngine.Object.Instantiate(Database);
        try
        {
            var plan = Plan(fighter);
            var batch = new AnalyticsBatchCoordinator(plan, entry =>
            {
                bool second = entry.MatchIndex == 1;
                var selected = second && changed == "fighter" ? otherFighter : fighter;
                var effects = second && changed == "catalog" ? otherCatalog.Catalog : catalog.Catalog;
                var database = second && changed == "database" ? otherDatabase : Database;
                return Settings(entry, selected, selected, effects, database);
            }, Policy(), continueOnFailure: true, maximumTicks: 1);
            var result = batch.Advance(16);
            Assert.That(result.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Completed));
            Assert.That(result.AttemptedCount, Is.EqualTo(2));
            Assert.That(result.Entries[0].RunResult.Status, Is.EqualTo(AnalyticsBatchMatchStatus.TickLimitReached));
            Assert.That(result.Entries[1].Status, Is.EqualTo(AnalyticsBatchEntryStatus.ConfigurationChanged));
            Assert.That(result.Entries[1].RunResult, Is.Null);
            Assert.That(result.Entries[1].AcceptedCapture, Is.Null);
            Assert.That(result.AcceptedCaptureCount, Is.EqualTo(1));
            Assert.That(result.TotalTicks, Is.EqualTo(1));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(otherFighter);
            UnityEngine.Object.DestroyImmediate(otherDatabase);
        }
    }

    [Test]
    public void BatchAcceptance_MirrorCannotUseTwoDifferentDefinitionsWithSameId()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Bones");
        var clone = UnityEngine.Object.Instantiate(fighter);
        try
        {
            var batch = new AnalyticsBatchCoordinator(Plan(fighter), entry =>
                Settings(entry, fighter, clone, catalog.Catalog), Policy());
            var result = batch.Advance();
            Assert.That(result.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.StoppedOnFailure));
            Assert.That(result.Entries[0].Status, Is.EqualTo(AnalyticsBatchEntryStatus.ConfigurationChanged));
            Assert.That(result.TotalTicks, Is.Zero);
            Assert.That(result.AcceptedCaptureCount, Is.Zero);
        }
        finally { UnityEngine.Object.DestroyImmediate(clone); }
    }

    [Test]
    public void BatchAcceptance_IndependentSessionsMayUseDifferentDefinitionAssets()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Bones");
        var clone = UnityEngine.Object.Instantiate(fighter);
        try
        {
            var plan = Plan(fighter);
            var a = new AnalyticsBatchCoordinator(plan, entry => Settings(entry, fighter, fighter, catalog.Catalog),
                Policy(), maximumTicks: 1);
            var b = new AnalyticsBatchCoordinator(plan, entry => Settings(entry, clone, clone, catalog.Catalog),
                Policy(), maximumTicks: 1);
            Assert.That(a.Advance().Entries.Single().RunResult.Status, Is.EqualTo(AnalyticsBatchMatchStatus.TickLimitReached));
            Assert.That(b.Advance().Entries.Single().RunResult.Status, Is.EqualTo(AnalyticsBatchMatchStatus.TickLimitReached));
            Assert.That(a.LastSnapshot.BatchId, Is.Not.EqualTo(b.LastSnapshot.BatchId));
        }
        finally { UnityEngine.Object.DestroyImmediate(clone); }
    }

    [Test]
    public void BatchAcceptance_StandaloneRunnerWrongThreadCannotConsumeRunnerOrCleanup()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Bones");
        var plan = Plan(fighter);
        var entry = plan.Matches[0];
        var settings = Settings(entry, fighter, fighter, catalog.Catalog);
        var runner = new AnalyticsBatchMatchRunner();
        var policy = Policy();
        AnalyticsBatchMatchResult rejected = null;
        bool? cleanup = null;
        var thread = new Thread(() =>
        {
            rejected = runner.Run(plan, entry, settings, policy, maximumTicks: 1);
            cleanup = runner.TryCleanup();
        });
        thread.Start();
        Assert.That(thread.Join(5000), Is.True);
        Assert.That(rejected.Status, Is.EqualTo(AnalyticsBatchMatchStatus.WrongThread));
        Assert.That(cleanup, Is.False);
        Assert.That(runner.LastResult, Is.Null);
        Assert.That(runner.HasPendingCleanup, Is.False);
        var valid = runner.Run(plan, entry, settings, policy, maximumTicks: 1);
        Assert.That(valid.Status, Is.EqualTo(AnalyticsBatchMatchStatus.TickLimitReached));
        Assert.That(runner.HasPendingCleanup, Is.False);
    }

    [Test]
    public void BatchAcceptance_DevelopmentHostAndRunnerAgreeOnEditorAvailability()
    {
        Assert.That(AnalyticsBatchMatchRunner.IsDevelopmentAvailable, Is.True);
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Bones");
        var entry = Plan(fighter).Matches[0];
        using var controller = MatchController.CreateReactionAware(Settings(entry, fighter, fighter, catalog.Catalog));
        Assert.That(controller.InitializeMatch().Success, Is.True);
        var host = MatchDecisionHost.CreateDevelopmentBatch(controller);
        Assert.That(host.IsDevelopmentBatch, Is.True);
        Assert.That(host.HumanPlayerId, Is.Null);
        Assert.That(controller.AbortMatch().Success, Is.True);
    }

    [Test]
    public void BatchAcceptance_ActualExecutionAndPublicationDoNotAdvanceIndependentRandomStreams()
    {
        using var root = new Root();
        using var catalog = new EffectCatalogTestFixture();
        var actual = new RandomService(412);
        var untouched = new RandomService(412);
        var fighter = LoadFighter("Bones");
        var batch = new AnalyticsBatchCoordinator(Plan(fighter), entry => Settings(entry, fighter, fighter, catalog.Catalog),
            Policy(), continueOnFailure: true, maximumTicks: 1);
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(batch.Advance(16), true);
        Assert.That(result.IsPublished, Is.True);
        for (int i = 0; i < 8; i++)
        {
            Assert.That(actual.NextGameplay(0, 10000), Is.EqualTo(untouched.NextGameplay(0, 10000)));
            Assert.That(actual.NextPlanning(0, 10000), Is.EqualTo(untouched.NextPlanning(0, 10000)));
            Assert.That(actual.NextNonGameplay(0, 10000), Is.EqualTo(untouched.NextNonGameplay(0, 10000)));
            Assert.That(actual.GetDeckRandom(0).Next(), Is.EqualTo(untouched.GetDeckRandom(0).Next()));
            Assert.That(actual.GetDeckRandom(1).Next(), Is.EqualTo(untouched.GetDeckRandom(1).Next()));
        }
    }

    [Test]
    public void BatchAcceptance_StorageFailureCannotAffectAnIndependentActiveMatch()
    {
        using var root = new Root();
        using var catalog = new EffectCatalogTestFixture();
        var live = StartMatch();
        var control = StartMatch();
        var owner = live.ActivePlayer.PlayerId;
        var events = live.GameplayEventCount;
        var deckOne = GetOrderedDeckIds(live.PlayerOne);
        var deckTwo = GetOrderedDeckIds(live.PlayerTwo);
        int durabilityOne = live.PlayerOne.Durability.CurrentDurability;
        int durabilityTwo = live.PlayerTwo.Durability.CurrentDurability;
        var fighter = LoadFighter("Bones");
        var batch = new AnalyticsBatchCoordinator(Plan(fighter), entry => Settings(entry, fighter, fighter, catalog.Catalog),
            Policy(), maximumTicks: 1);
        var terminal = batch.Advance();
        Directory.CreateDirectory(root.PathName);
        string blocked = Path.Combine(root.PathName, "blocked");
        File.WriteAllText(blocked, "not a directory");
        var result = new AnalyticsBatchPublisher(blocked, Policy()).Publish(terminal, true);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.StorageUnavailable));
        Assert.That(live.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(live.ActivePlayer.PlayerId, Is.EqualTo(owner));
        Assert.That(live.GameplayEventCount, Is.EqualTo(events));
        Assert.That(GetOrderedDeckIds(live.PlayerOne), Is.EqualTo(deckOne));
        Assert.That(GetOrderedDeckIds(live.PlayerTwo), Is.EqualTo(deckTwo));
        Assert.That(live.PlayerOne.Durability.CurrentDurability, Is.EqualTo(durabilityOne));
        Assert.That(live.PlayerTwo.Durability.CurrentDurability, Is.EqualTo(durabilityTwo));
        for (int i = 0; i < 8; i++)
            Assert.That(live.Randomness.NextGameplay(0, 10000), Is.EqualTo(control.Randomness.NextGameplay(0, 10000)));
        Assert.That(live.AbortMatch().Success, Is.True);
        Assert.That(control.AbortMatch().Success, Is.True);
    }

    private static AnalyticsCaptureClosure PrestartAbort(AnalyticsBatchMatchPlan entry)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var finalized = new AnalyticsFinalizedMatch(id, entry.Seed, 1, MatchStatus.Aborted, 0, 0,
            "InitializationFailed", null, null, now, now, null, null, null, null, null, null,
            null, null, null, null, null, null, AnalyticsCompletedRecordAvailability.Aborted);
        return new AnalyticsCaptureClosure(id, entry.Seed, AnalyticsCaptureCloseReason.Aborted,
            1, 1, false, 0, 0, false, true, now, null, null, null, finalized,
            null, null, null, null, null, null, null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BatchAcceptance_PrestartAbortOrStartupFaultRemainsValidEvidence(bool fault)
    {
        using var root = new Root();
        var plan = Plan(LoadFighter("Bones"));
        var entry = plan.Matches[0];
        var capture = fault ? new AnalyticsCaptureClosure(Guid.NewGuid(), entry.Seed,
            AnalyticsCaptureCloseReason.ProcessingFault, 1, 0, true, 0, 0, true, false,
            DateTimeOffset.UtcNow, null, null, null, null, null, null, null, null, null, null, null)
            : PrestartAbort(entry);
        var run = new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.InitializationFailed, entry,
            final: fault ? (MatchStatus?)null : MatchStatus.Aborted, capture: capture);
        Assert.That(AnalyticsBatchCoordinator.ValidCapture(plan, entry, run), Is.True);
        var row = new AnalyticsBatchEntryResult(entry, AnalyticsBatchEntryStatus.Failed, run, capture);
        var terminal = new AnalyticsBatchExecutionSnapshot(Guid.NewGuid(), plan,
            AnalyticsBatchExecutionStatus.StoppedOnFailure, new[] { row }, Policy());
        var result = new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(terminal, true);
        Assert.That(result.IsPublished, Is.True, result.CaptureFailure + ":" + result.ReportFailure);
        Assert.That(result.BalanceEligibleCount, Is.Zero);
        var storage = new AnalyticsLocalStorage(Path.Combine(result.PublishedDirectory, AnalyticsBatchPublisher.CapturesDirectory), Policy());
        Assert.That(storage.Load(capture.MatchId, out var decoded), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(decoded.Kind, Is.EqualTo(fault ? AnalyticsStoredCaptureKind.Partial : AnalyticsStoredCaptureKind.Aborted));
        Assert.That(decoded.Capture.StartInfo, Is.Null);
        Assert.That(decoded.Capture.HasProcessingFault, Is.EqualTo(fault));
        Assert.That(decoded.Capture.FinalizedMatch?.WinnerPlayerIndex, Is.Null);
    }

    [Test]
    public void BatchAcceptance_FinalStatusMismatchCannotEnterPublishedCohort()
    {
        using var root = new Root();
        var plan = Plan(LoadFighter("Bones"));
        var entry = plan.Matches[0];
        var capture = PrestartAbort(entry);
        var result = new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.ExecutionFailed, entry,
            final: MatchStatus.Completed, capture: capture);
        Assert.That(AnalyticsBatchCoordinator.ValidCapture(plan, entry, result), Is.False);
        var row = new AnalyticsBatchEntryResult(entry, AnalyticsBatchEntryStatus.Failed, result, capture);
        var terminal = new AnalyticsBatchExecutionSnapshot(Guid.NewGuid(), plan,
            AnalyticsBatchExecutionStatus.StoppedOnFailure, new[] { row }, Policy());
        Assert.That(new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(terminal).Status,
            Is.EqualTo(AnalyticsBatchPublicationStatus.InvalidSnapshot));
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [Test]
    public void BatchAcceptance_LegacyArchiveCannotBeReplacedByVersionTwoManifest()
    {
        using var root = new Root();
        var batch = new AnalyticsBatchCoordinator(Plan(LoadFighter("Bones")), _ => null, Policy());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var terminal = batch.Advance(16, cancellation.Token);
        string legacy = Path.Combine(root.PathName, terminal.BatchId.ToString("N"));
        Directory.CreateDirectory(legacy);
        string manifest = Path.Combine(legacy, AnalyticsBatchPublisher.ManifestFileName);
        const string original = "{\"ManifestVersion\":1}";
        File.WriteAllText(manifest, original);
        Assert.That(new AnalyticsBatchPublisher(root.PathName, Policy()).Publish(terminal).Status,
            Is.EqualTo(AnalyticsBatchPublicationStatus.IdentityConflict));
        Assert.That(File.ReadAllText(manifest), Is.EqualTo(original));
    }
}
