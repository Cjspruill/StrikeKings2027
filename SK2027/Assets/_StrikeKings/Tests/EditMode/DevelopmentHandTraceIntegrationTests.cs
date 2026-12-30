using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Analytics;

public class DevelopmentHandTraceIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsSettings Policy(bool hidden = true, bool persist = true, bool export = true) =>
        new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: persist,
            localExportEnabled: export, developmentHiddenHandDetailsRequested: hidden);

    private MatchSettings Settings(EffectDefinitionCatalog catalog)
    {
        var s = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 321);
        return new MatchSettings(s.Mode, MatchInputScheme.KeyboardMouse, AIDifficulty.Easy,
            s.Seed, s.CardDatabase, s.PlayerOneFighter, s.PlayerTwoFighter,
            s.ReactionClaimDurationSeconds, catalog);
    }

    private DevelopmentMatchScenario Scenario() => new DevelopmentMatchScenario("private-opening",
        Enumerable.Repeat(DeckRules.Rules.First(x => x.CardType == CardType.Energy).CardId, 5));

    [DataContract] private sealed class Card
    {
        [DataMember] public string CardId;
        [DataMember] public long CardInstanceId;
    }
    [DataContract] private sealed class Hand
    {
        [DataMember] public int PlayerIndex;
        [DataMember] public Card[] Cards;
    }
    [DataContract] private sealed class Row
    {
        [DataMember] public long SequenceNumber;
        [DataMember] public long CardInstanceId;
        [DataMember] public Hand[] HandsAfterPublication;
    }
    [DataContract] private sealed class Trace
    {
        [DataMember] public int TraceVersion;
        [DataMember] public bool OpeningHandsAvailable;
        [DataMember] public Hand[] OpeningHands;
        [DataMember] public Row[] Cards;
    }

    private static Trace Read(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return (Trace)new DataContractJsonSerializer(typeof(Trace)).ReadObject(stream);
    }

    private sealed class Root : IDisposable
    {
        public string PathName { get; } = Path.Combine(Path.GetTempPath(), "SK-Private-" + Guid.NewGuid().ToString("N"));
        public void Dispose() { if (Directory.Exists(PathName)) Directory.Delete(PathName, true); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PrivateTrace_OpeningEvidenceIsActualAndOrdinaryStorageRedacted(bool controlled)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = controlled ? null : MatchController.CreateDevelopmentBatch(Settings(catalog.Catalog));
        using var debug = controlled ? DebugMatchController.Create(Settings(catalog.Catalog), Scenario()) : null;
        var controller = controlled ? debug.Controller : c;
        using var recorder = new AnalyticsRecorder(Policy(), "game", "rules");
        Assert.That(recorder.TryAttach(controller), Is.True);
        var initial = controlled ? debug.InitializeMatch() : controller.InitializeMatch();
        Assert.That(initial.Success, Is.True);
        Assert.That(controlled ? recorder.TryInitializeDevelopmentScenario(debug) :
            recorder.TryInitializeParticipants(MatchDecisionHost.CreateDevelopmentBatch(controller)), Is.True);
        Assert.That(recorder.TryBuildDevelopmentCardTrace(Policy(), out _), Is.False);
        Assert.That(controller.AbortMatch().Success, Is.True);
        Assert.That(recorder.TryBuildDevelopmentCardTrace(Policy(), out var json), Is.True);
        var trace = Read(json);
        Assert.That(trace.TraceVersion, Is.EqualTo(2));
        Assert.That(trace.OpeningHandsAvailable, Is.True);
        Assert.That(trace.OpeningHands.Select(x => x.PlayerIndex), Is.EqualTo(new[] { 0, 1 }));
        var actual = new[] { initial.PlayerOneHandResult.DrawnCards, initial.PlayerTwoHandResult.DrawnCards };
        for (int i = 0; i < 2; i++)
        {
            Assert.That(trace.OpeningHands[i].Cards.Select(x => x.CardId), Is.EqualTo(actual[i].Select(x => x.CardId)));
            Assert.That(trace.OpeningHands[i].Cards.Select(x => x.CardInstanceId), Is.EqualTo(actual[i].Select(x => (long)x.InstanceId)));
        }
        Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), recorder.CaptureClosure, out var ordinary), Is.True);
        Assert.That(ordinary, Does.Not.Contain("OpeningHands").And.Not.Contain("HandsAfterPublication"));
    }

    [Test]
    public void PrivateTrace_LegacyHostDoesNotInventOpeningEvidence()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = MatchController.CreateReactionAware(Settings(catalog.Catalog));
        using var recorder = new AnalyticsRecorder(Policy(), "game", "rules");
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(recorder.TryInitializeParticipants(MatchDecisionHost.CreateDevelopmentBatch(c)), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(recorder.TryBuildDevelopmentCardTrace(Policy(), out var json), Is.True);
        Assert.That(Read(json).OpeningHandsAvailable, Is.False);
        Assert.That(Read(json).OpeningHands, Is.Null);
    }

    [TestCase(false, true, true, true)]
    [TestCase(true, false, true, true)]
    [TestCase(true, true, false, true)]
    [TestCase(true, true, true, false)]
    public void PrivateTrace_DeniedCaptureOrStoragePolicyDoesNotCreateDirectory(
        bool originalHidden, bool originalPersist, bool targetHidden, bool targetExport)
    {
        using var root = new Root();
        using var catalog = new EffectCatalogTestFixture();
        using var debug = DebugMatchController.Create(Settings(catalog.Catalog), Scenario());
        using var recorder = new AnalyticsRecorder(Policy(originalHidden, originalPersist), "game", "rules");
        Assert.That(recorder.TryAttach(debug.Controller), Is.True);
        Assert.That(debug.InitializeMatch().Success, Is.True);
        Assert.That(recorder.TryInitializeDevelopmentScenario(debug), Is.True);
        Assert.That(debug.Controller.AbortMatch().Success, Is.True);
        var storage = new AnalyticsLocalStorage(root.PathName, Policy(targetHidden, export: targetExport));
        Assert.That(storage.SaveDevelopmentCardTrace(recorder), Is.EqualTo(AnalyticsSaveResult.Disabled));
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [Test]
    public void PrivateTrace_UnenrolledDevelopmentControllerCannotExport()
    {
        using var root = new Root();
        using var catalog = new EffectCatalogTestFixture();
        using var debug = DebugMatchController.Create(Settings(catalog.Catalog), Scenario());
        using var recorder = new AnalyticsRecorder(Policy(), "game", "rules");
        Assert.That(recorder.TryAttach(debug.Controller), Is.True);
        Assert.That(debug.InitializeMatch().Success, Is.True);
        Assert.That(debug.Controller.AbortMatch().Success, Is.True);
        Assert.That(recorder.TryBuildDevelopmentCardTrace(Policy(), out _), Is.False);
        Assert.That(new AnalyticsLocalStorage(root.PathName, Policy()).SaveDevelopmentCardTrace(recorder),
            Is.EqualTo(AnalyticsSaveResult.InvalidCapture));
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PrivateTrace_ExplicitSidecarIsIdempotentAndNeverOverwrites(bool alias)
    {
        using var root = new Root();
        using var catalog = new EffectCatalogTestFixture();
        using var debug = DebugMatchController.Create(Settings(catalog.Catalog), Scenario());
        using var recorder = new AnalyticsRecorder(Policy(), "game", "rules");
        var storage = new AnalyticsLocalStorage(root.PathName, Policy());
        Assert.That(recorder.TryAttach(debug.Controller), Is.True);
        Assert.That(debug.InitializeMatch().Success, Is.True);
        Assert.That(recorder.TryInitializeDevelopmentScenario(debug), Is.True);
        Assert.That(storage.SaveDevelopmentCardTrace(recorder), Is.EqualTo(AnalyticsSaveResult.CaptureNotClosed));
        Assert.That(Directory.Exists(root.PathName), Is.False);
        Assert.That(debug.Controller.AbortMatch().Success, Is.True);
        Assert.That(storage.SaveDevelopmentCardTrace(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
        var folder = Path.Combine(root.PathName, AnalyticsLocalStorage.DevelopmentTraceDirectory);
        var path = Directory.GetFiles(folder).Single();
        Assert.That(Read(File.ReadAllText(path)).OpeningHandsAvailable, Is.True);
        Assert.That(storage.SaveDevelopmentCardTrace(recorder), Is.EqualTo(AnalyticsSaveResult.AlreadyStored));
        Assert.That(storage.Load(recorder.CaptureClosure.MatchId, out _), Is.EqualTo(AnalyticsLoadResult.NotFound));
        Assert.That(storage.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
        Assert.That(storage.Load(recorder.CaptureClosure.MatchId, out _), Is.EqualTo(AnalyticsLoadResult.Loaded));
        if (alias) path = Path.Combine(folder, recorder.CaptureClosure.MatchId.ToString("D") + ".json");
        File.WriteAllText(path, "conflict");
        Assert.That(storage.SaveDevelopmentCardTrace(recorder), Is.EqualTo(AnalyticsSaveResult.IdentityConflict));
        Assert.That(File.ReadAllText(path), Is.EqualTo("conflict"));
        recorder.Dispose();
        Assert.That(storage.SaveDevelopmentCardTrace(recorder), Is.EqualTo(AnalyticsSaveResult.InvalidCapture));
    }

    [Test]
    public void PrivateTrace_RealDrawObservesBothCommittedHands()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var debug = DebugMatchController.Create(Settings(catalog.Catalog), Scenario());
        using var recorder = new AnalyticsRecorder(Policy(), "game", "rules");
        var c = debug.Controller;
        var snapshots = new Dictionary<long, long[][]>();
        var observer = new AcceptanceGameplayObserver(e =>
        {
            if (e.Payload is CardGameplayEventPayload)
                snapshots[e.SequenceNumber] = new[] { c.PlayerOne, c.PlayerTwo }.Select(p =>
                    p.GetCardsInZone(CardZone.Hand).Select(x => (long)x.InstanceId).OrderBy(x => x).ToArray()).ToArray();
        });
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(debug.InitializeMatch().Success, Is.True);
        Assert.That(recorder.TryInitializeDevelopmentScenario(debug), Is.True);
        long before = c.GameplayEventCount;
        bool drew = false;
        for (int i = 0; i < 1024 && c.IsActive; i++)
        {
            debug.Tick(i * AnalyticsBatchMatchRunner.SyntheticTickSeconds);
            drew = drew || c.CreateGameplayHistorySnapshot().Events.Any(x =>
                x.SequenceNumber > before && x.EventType == GameplayEventType.CardDrawn);
            if (drew && c.CanAbortMatch()) break;
        }
        Assert.That(drew && c.CanAbortMatch(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(recorder.TryBuildDevelopmentCardTrace(Policy(), out var json), Is.True);
        var rows = Read(json).Cards;
        Assert.That(rows, Is.Not.Empty);
        Assert.That(rows.Select(x => x.SequenceNumber).Distinct().Count(), Is.EqualTo(rows.Length));
        foreach (var row in rows)
        {
            Assert.That(snapshots.ContainsKey(row.SequenceNumber), Is.True);
            Assert.That(row.HandsAfterPublication.Select(x => x.PlayerIndex), Is.EqualTo(new[] { 0, 1 }));
            for (int i = 0; i < 2; i++)
                Assert.That(row.HandsAfterPublication[i].Cards.Select(x => x.CardInstanceId),
                    Is.EqualTo(snapshots[row.SequenceNumber][i]));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PrivateTrace_BatchTargetIsOptionalAndDoesNotAlterRun(bool enabled)
    {
        using var root = new Root();
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Abraxas");
        var plan = AnalyticsBatchPlan.Create(new[] { fighter.FighterId }, new[] { AIDifficulty.Easy },
            1, 123, "game", "rules");
        MatchSettings Factory(AnalyticsBatchMatchPlan entry) => new MatchSettings(MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse, entry.Difficulty, entry.Seed, Database, fighter, fighter,
            MatchSettings.DefaultReactionClaimDurationSeconds, catalog.Catalog);
        var baseline = new AnalyticsBatchMatchRunner().Run(plan, plan.Matches[0], Factory(plan.Matches[0]), Policy(), maximumTicks: 1);
        var target = new AnalyticsLocalStorage(root.PathName, Policy(hidden: enabled));
        var run = new AnalyticsBatchCoordinator(plan, Factory, Policy(), target,
            continueOnFailure: true, maximumTicks: 1).Advance().Entries[0].RunResult;
        Assert.That(run, Is.Not.Null);
        Assert.That(run.Status, Is.EqualTo(baseline.Status));
        Assert.That(run.TickCount, Is.EqualTo(baseline.TickCount));
        Assert.That(run.FinalMatchStatus, Is.EqualTo(baseline.FinalMatchStatus));
        Assert.That(run.DevelopmentTraceSaveResult, Is.EqualTo(enabled ? AnalyticsSaveResult.Saved : AnalyticsSaveResult.Disabled));
        Assert.That(baseline.DevelopmentTraceSaveResult, Is.Null);
        Assert.That(Directory.Exists(root.PathName), Is.EqualTo(enabled));
        if (enabled)
            Assert.That(Read(File.ReadAllText(Directory.GetFiles(Path.Combine(root.PathName,
                AnalyticsLocalStorage.DevelopmentTraceDirectory)).Single())).OpeningHandsAvailable, Is.True);
    }
}
