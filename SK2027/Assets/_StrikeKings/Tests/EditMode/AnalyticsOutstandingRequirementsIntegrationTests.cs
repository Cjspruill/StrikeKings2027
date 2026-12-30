using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsOutstandingRequirementsIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsSettings Policy(bool hidden = false, bool persist = true, bool export = true)
        => new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: persist,
            localExportEnabled: export, developmentHiddenHandDetailsRequested: hidden);

    private AnalyticsCaptureClosure Capture(string revision = null, bool completed = false)
    {
        var c = CreateMatch(seed: 123, mode: MatchMode.LocalPlayerVsPlayer);
        using var r = new AnalyticsRecorder(Policy(), "game", "rules", revision);
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        if (completed)
        {
            Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
            var loser = c.PlayerTwo;
            var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
            Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        }
        else Assert.That(c.AbortMatch().Success, Is.True);
        return r.CaptureClosure;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Reconciliation_TimelineMatchesClosedHistoryAndRoundTrips(bool complete)
    {
        var c = CreateMatch(seed: 123, mode: MatchMode.LocalPlayerVsPlayer);
        using var r = new AnalyticsRecorder(Policy(), "game", "rules", "cards-17");
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(r.CaptureClosure, Is.Null);
        if (complete)
        {
            Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
            var loser = c.PlayerTwo;
            var d = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
            Assert.That(c.ResolveResourceVictory(loser, d).IsMatchCompleted, Is.True);
        }
        else Assert.That(c.AbortMatch().Success, Is.True);
        var actual = c.CreateGameplayHistorySnapshot().Events;
        var closure = r.CaptureClosure;
        var timeline = closure.EventTimeline;
        Assert.That(timeline.IsTruncated, Is.False);
        Assert.That(timeline.AcceptedEventCount, Is.EqualTo(closure.AcceptedEventCount));
        Assert.That(timeline.Events.Select(x => x.SequenceNumber), Is.EqualTo(actual.Select(x => x.SequenceNumber)));
        Assert.That(timeline.Events.Select(x => x.EventType), Is.EqualTo(actual.Select(x => x.EventType.ToString())));
        Assert.That(timeline.Events.Select(x => x.SourcePlayerIndex), Is.EqualTo(actual.Select(x => x.SourcePlayerIndex)));
        Assert.That(timeline.Events.Select(x => x.TargetPlayerIndex), Is.EqualTo(actual.Select(x => x.TargetPlayerIndex)));
        Assert.That(timeline.Events.Select(x => x.TurnNumber), Is.EqualTo(actual.Select(x => x.TurnNumber)));
        Assert.That(timeline.Events.Select(x => x.RoundNumber), Is.EqualTo(actual.Select(x => x.RoundNumber)));
        var stored = AnalyticsStorageIntegrationTests.RoundTrip(closure);
        Assert.That(stored.Capture.EventTimeline.Events.Count, Is.EqualTo(timeline.Events.Count));
        Assert.That(stored.Capture.StartInfo.ContentRevision, Is.EqualTo("cards-17"));
        Assert.That(stored.Capture.StartInfo.InputScheme, Is.EqualTo(c.Settings.InputScheme.ToString()));
        Assert.That(stored.Capture.StartInfo.ReactionClaimDurationSeconds, Is.EqualTo((double)c.Settings.ReactionClaimDurationSeconds));
    }

    [Test]
    public void Reconciliation_PrivateCardLifecycleIsRedactedEvenWhenRequestedInNormalMatch()
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = new AnalyticsRecorder(Policy(hidden: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        var draws = r.CaptureClosure.EventTimeline.Events.Where(x => x.EventType == GameplayEventType.CardDrawn.ToString()).ToArray();
        Assert.That(draws, Is.Not.Empty);
        Assert.That(draws.All(x => x.PlayedCardId == null && x.PlayedCardInstance == null), Is.True);
        Assert.That(r.TryBuildDevelopmentCardTrace(Policy(hidden: true), out var trace), Is.False);
        Assert.That(trace, Is.Null);
        Assert.That(AnalyticsStorageCodec.TrySerialize(r.Settings, r.CaptureClosure, out var json), Is.True);
        Assert.That(json, Does.Not.Contain("DevelopmentCardBundle").And.Not.Contain("FirstEligibleSequence"));
    }

    [TestCase(true, true, true, true)]
    [TestCase(false, true, true, false)]
    [TestCase(true, false, true, false)]
    [TestCase(true, true, false, false)]
    public void Reconciliation_EditorTraceRequiresTrustedHostAndBothPolicies(bool requested, bool persist, bool export, bool expected)
    {
        using var catalog = new EffectCatalogTestFixture();
        var settings = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        using var c = MatchController.CreateReactionAware(new MatchSettings(settings.Mode,
            MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, settings.Seed, settings.CardDatabase,
            settings.PlayerOneFighter, settings.PlayerTwoFighter, settings.ReactionClaimDurationSeconds,
            catalog.Catalog));
        using var r = new AnalyticsRecorder(Policy(hidden: requested, persist: persist));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var host = MatchDecisionHost.CreateDevelopmentBatch(c);
        Assert.That(r.TryInitializeParticipants(host), Is.True);
        Assert.That(r.TryBuildDevelopmentCardTrace(Policy(hidden: true), out _), Is.False);

        // Reaction-aware matches reject untimed, direct phase commands.
        // Exercise the actual enrolled development host with monotonic
        // synthetic time; do not bypass readiness or reaction authority.
        long beforeDraw = c.GameplayEventCount;
        bool observedDraw = false;
        const int maximumTicks = 1024;
        for (int tick = 0; tick < maximumTicks && c.IsActive; tick++)
        {
            host.Tick(tick * AnalyticsBatchMatchRunner.SyntheticTickSeconds);
            observedDraw = observedDraw || c.CreateGameplayHistorySnapshot().Events.Any(e =>
                e.SequenceNumber > beforeDraw && e.EventType == GameplayEventType.CardDrawn);
            if (observedDraw && c.CanAbortMatch())
                break;
        }

        Assert.That(observedDraw, Is.True, "The trusted host must publish a real post-enrollment draw.");
        Assert.That(c.IsActive, Is.True, "The fixture must remain active until its explicit abort.");
        Assert.That(c.CanAbortMatch(), Is.True, "The trusted host must reach a safe abort boundary.");
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.TryBuildDevelopmentCardTrace(Policy(hidden: true, export: export), out var json), Is.EqualTo(expected));
        if (expected)
        {
            Assert.That(json, Does.Contain("CardDrawn").And.Contain("CardInstanceId"));
            Assert.That(r.TryBuildDevelopmentCardTrace(Policy(hidden: false), out _), Is.False);
            Assert.That(AnalyticsStorageCodec.TrySerialize(r.Settings, r.CaptureClosure, out var ordinary), Is.True);
            Assert.That(ordinary, Does.Not.Contain("FirstEligibleSequence"));
        }
        else Assert.That(json, Is.Null);
        r.Dispose();
        Assert.That(r.TryBuildDevelopmentCardTrace(Policy(hidden: true), out _), Is.False);
    }

    [TestCase("\"TimelineVersion\":1", "\"TimelineVersion\":99")]
    [TestCase("\"SequenceNumber\":1", "\"SequenceNumber\":0")]
    [TestCase("\"IsTruncated\":false", "\"IsTruncated\":true")]
    public void Reconciliation_InvalidTimelineWireIsRejected(string original, string changed)
    {
        var capture = Capture();
        Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), capture, out var json), Is.True);
        Assert.That(json, Does.Contain(original));
        Assert.That(AnalyticsStorageCodec.TryDeserialize(json.Replace(original, changed), out _), Is.False);
    }

    [Test]
    public void Reconciliation_LegacyRecordWithoutTimelineOrNewStartFieldsRemainsReadable()
    {
        var wire = AnalyticsStorageWire.Envelope.From(Capture());
        wire.EventTimeline = null;
        wire.StartInfo.ContentRevision = null;
        wire.StartInfo.InputScheme = null;
        wire.StartInfo.ReactionClaimDurationSeconds = null;
        var old = wire.ToCapture();
        Assert.That(old.EventTimeline, Is.Null);
        var decoded = AnalyticsStorageIntegrationTests.RoundTrip(old).Capture;
        Assert.That(decoded.StartInfo.ContentRevision, Is.Null);
        Assert.That(decoded.StartInfo.InputScheme, Is.Null);
        Assert.That(decoded.StartInfo.ReactionClaimDurationSeconds, Is.Null);
        Assert.That(decoded.EventTimeline, Is.Null);
    }

    [Test]
    public void Reconciliation_BoundedTimelineRejectsOversizedWireAndAllowsExplicitPrefix()
    {
        var closure = Capture();
        var wire = closure.EventTimeline.ToWire();
        wire.Events = wire.Events.Take(1).ToArray();
        wire.IsTruncated = true;
        var prefix = wire.ToContract(closure.AcceptedEventCount, closure.HasStarted, closure.HasTerminalEvent, closure.EventTally);
        Assert.That(prefix.IsTruncated, Is.True);
        Assert.That(prefix.Events.Count, Is.EqualTo(1));
        wire.Events = Enumerable.Repeat(wire.Events[0], AnalyticsEventTimeline.MaximumRows + 1).ToArray();
        Assert.Throws<SerializationException>(() => wire.ToContract(closure.AcceptedEventCount,
            closure.HasStarted, closure.HasTerminalEvent, closure.EventTally));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase(" leading")]
    [TestCase("trailing ")]
    public void Reconciliation_ExplicitContentRevisionCannotBeBlankOrAmbiguous(string revision)
    {
        Assert.Throws<ArgumentException>(() => new AnalyticsRecorder(Policy(), "game", "rules", revision));
        Assert.Throws<ArgumentException>(() => AnalyticsBatchPlan.Create(new[] { "Bones" },
            new[] { AIDifficulty.Easy }, 1, 1, "game", "rules", revision));
    }

    [Test]
    public void Reconciliation_ContentRevisionDoesNotAlterSeededBatchPlan()
    {
        var old = AnalyticsBatchPlan.Create(new[] { "Bones" }, new[] { AIDifficulty.Easy }, 1, 123, "game", "rules");
        var revised = AnalyticsBatchPlan.Create(new[] { "Bones" }, new[] { AIDifficulty.Easy }, 1, 123, "game", "rules", "cards-2");
        Assert.That(old.ContentRevision, Is.Null);
        Assert.That(revised.ContentRevision, Is.EqualTo("cards-2"));
        Assert.That(revised.Matches.Select(x => x.Seed), Is.EqualTo(old.Matches.Select(x => x.Seed)));
        Assert.That(revised.Matches.Select(x => x.OpeningPlayerIndex), Is.EqualTo(old.Matches.Select(x => x.OpeningPlayerIndex)));
    }

    [Test]
    public void Reconciliation_RevisionSeparatesBalanceCohortsAndExportsProvenance()
    {
        string path = Path.Combine(Path.GetTempPath(), "SK-Reconciliation-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new AnalyticsLocalStorage(path, Policy());
            foreach (var revision in new[] { "cards-1", "cards-2" })
            {
                var c = CreateMatch(seed: 123, mode: MatchMode.LocalPlayerVsPlayer);
                using var r = new AnalyticsRecorder(Policy(), "game", "rules", revision);
                Assert.That(r.TryAttach(c), Is.True);
                Assert.That(c.InitializeMatch().Success, Is.True);
                Assert.That(c.AbortMatch().Success, Is.True);
                Assert.That(storage.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
            }
            var analysis = new AnalyticsBalanceAnalyzer(storage).Analyze();
            Assert.That(analysis.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
            Assert.That(analysis.Cohorts.Count, Is.EqualTo(2));
            Assert.That(analysis.Cohorts.Select(x => x.Key.ContentRevision), Is.EqualTo(new[] { "cards-1", "cards-2" }));
            var json = new AnalyticsExportBuilder(storage).Build(AnalyticsExportFormat.Json);
            Assert.That(json.Status, Is.EqualTo(AnalyticsExportStatus.Success));
            Assert.That(json.Files.Single().Content, Does.Contain("EventTimeline").And.Contain("cards-1"));
            var csv = new AnalyticsExportBuilder(storage).Build(AnalyticsExportFormat.Csv);
            Assert.That(csv.Status, Is.EqualTo(AnalyticsExportStatus.Success));
            Assert.That(csv.Files.Single(x => x.FileName == "match_start.csv").Content,
                Does.Contain("ContentRevision").And.Contain("cards-2"));
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    }
}
