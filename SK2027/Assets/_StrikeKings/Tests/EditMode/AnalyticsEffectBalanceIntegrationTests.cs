using System;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsEffectBalanceIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class Root : IDisposable
    {
        public string PathName { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-EffectBalance-" + Guid.NewGuid().ToString("N"));
        public AnalyticsLocalStorage Writer => new AnalyticsLocalStorage(PathName, Policy());
        public AnalyticsBalanceAnalyzer Analyzer(bool enabled = true) =>
            new AnalyticsBalanceAnalyzer(new AnalyticsLocalStorage(PathName,
                new AnalyticsSettings(localExportEnabled: enabled)));
        public void Dispose()
        {
            if (Directory.Exists(PathName)) Directory.Delete(PathName, true);
            else if (File.Exists(PathName)) File.Delete(PathName);
        }
    }

    private static AnalyticsSettings Policy() =>
        new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true);

    private AnalyticsCaptureClosure Save(Root root,
        AnalyticsStoredCaptureKind kind = AnalyticsStoredCaptureKind.Completed,
        int winner = 0, bool mirror = false, string version = "game-test",
        bool initialize = true)
    {
        var settings = CreateSettings("Abraxas", mirror ? "Abraxas" : "Bones",
            MatchMode.LocalPlayerVsPlayer, 123);
        using var c = MatchController.Create(settings);
        using var r = new AnalyticsRecorder(Policy(), version, "rules-test");
        Assert.That(r.TryAttach(c), Is.True);
        if (initialize)
        {
            Assert.That(c.InitializeMatch().Success, Is.True);
        }
        if (kind == AnalyticsStoredCaptureKind.Completed)
        {
            Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
            Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
            var loser = winner == 0 ? c.PlayerTwo : c.PlayerOne;
            var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
            Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        }
        else if (kind == AnalyticsStoredCaptureKind.Aborted)
        {
            if (!initialize) Assert.That(c.Match.TryBeginInitialization(), Is.True);
            Assert.That(c.AbortMatch().Success, Is.True);
        }
        else
        {
            Assert.That(r.TryDetach(), Is.True);
            if (initialize) Assert.That(c.AbortMatch().Success, Is.True);
        }
        Assert.That(root.Writer.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
        return r.CaptureClosure;
    }

    private static string PathFor(Root root, AnalyticsCaptureClosure capture, AnalyticsStoredCaptureKind kind)
    {
        string folder = kind == AnalyticsStoredCaptureKind.Completed ? AnalyticsLocalStorage.CompletedDirectory :
            kind == AnalyticsStoredCaptureKind.Aborted ? AnalyticsLocalStorage.AbortedDirectory :
            AnalyticsLocalStorage.PartialDirectory;
        return Path.Combine(root.PathName, folder, capture.MatchId.ToString("N") + ".json");
    }

    private static AnalyticsStorageWire.EffectStats Row(int target, string id, int applied = 0,
        int refreshed = 0, int triggered = 0, int consumed = 0, int expired = 0, int removed = 0) =>
        new AnalyticsStorageWire.EffectStats
        {
            PlayerIndex = target, EffectId = id, TimesApplied = applied, TimesRefreshed = refreshed,
            TimesTriggered = triggered, TimesConsumed = consumed, TimesExpired = expired, TimesRemoved = removed
        };

    private static AnalyticsStorageWire.Attribution Origin(int source, string card,
        AnalyticsStorageWire.EffectStats stats) => new AnalyticsStorageWire.Attribution
        {
            SourcePlayerIndex = source, SourceCardId = card, Statistics = stats
        };

    // Synthetic historical fixtures; real gameplay and full record acceptance
    // are tested in the separate MatchEffectAttackCost partial fixture.
    private static void Rewrite(Root root, AnalyticsCaptureClosure capture, AnalyticsStoredCaptureKind kind,
        AnalyticsStorageWire.EffectStats[] primary, params AnalyticsStorageWire.Attribution[] origins)
    {
        var wire = AnalyticsStorageWire.Envelope.From(capture);
        wire.EffectStatistics = primary;
        wire.EffectAttributions = origins;
        if (kind == AnalyticsStoredCaptureKind.Completed)
        {
            wire.CardStatistics = null;
            wire.FinalizedMatch.RecordAvailability = AnalyticsCompletedRecordAvailability.MissingStatistics.ToString();
            wire.FinalizedMatch.RecordSchemaVersion = null;
        }
        Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), wire.ToCapture(), out string json), Is.True);
        File.WriteAllText(PathFor(root, capture, kind), json);
    }

    private static AnalyticsBalanceAnalysisResult Analyze(Root root, AnalyticsRecordQuery query = null,
        bool skipInvalid = false)
    {
        var result = root.Analyzer().Analyze(query, skipInvalid);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
        foreach (var cohort in result.Cohorts)
        {
            Assert.That(cohort.EffectStatisticsSampleCount + cohort.MissingEffectStatisticsCount,
                Is.EqualTo(cohort.CompletedCount));
            Assert.That(cohort.EffectAttributionSampleCount + cohort.MissingEffectAttributionCount +
                cohort.InconsistentEffectAttributionCount, Is.EqualTo(cohort.CompletedCount));
            Assert.That(cohort.EffectAttributionSampleCount, Is.LessThanOrEqualTo(cohort.EffectStatisticsSampleCount));
            foreach (var m in cohort.EffectSummaries.Select(x => x.Metrics))
            {
                Assert.That(m.AvailableMatchCount, Is.EqualTo(cohort.EffectStatisticsSampleCount));
                Assert.That(m.ObservedMatchCount, Is.InRange(1, m.AvailableMatchCount));
                Assert.That(m.ActivatedMatchCount, Is.LessThanOrEqualTo(m.ObservedMatchCount));
                Assert.That(m.TriggeredWinRateDenominator, Is.EqualTo(m.TriggeredMatchCount));
            }
            foreach (var a in cohort.EffectAttributionSummaries)
            {
                Assert.That(a.Metrics.AvailableMatchCount, Is.EqualTo(cohort.EffectAttributionSampleCount));
                Assert.That(a.Metrics.ObservedMatchCount, Is.InRange(1, a.Metrics.AvailableMatchCount));
                Assert.That(a.Metrics.TriggeredWinRateDenominator, Is.EqualTo(a.Metrics.TriggeredMatchCount));
            }
        }
        return result;
    }

    private static AnalyticsBalanceEffectMetrics Effect(AnalyticsBalanceCohort group, int target, string id) =>
        group.EffectSummaries.Single(x => x.TargetPlayerIndex == target && x.EffectId == id).Metrics;

    [Test]
    public void EffectBalance_RealEmptyCollectionIsAvailableWithoutInventingEffects()
    {
        using var root = new Root();
        Save(root);
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.EffectStatisticsSampleCount, Is.EqualTo(1));
        Assert.That(group.EffectAttributionSampleCount, Is.EqualTo(1));
        Assert.That(group.EffectSummaries, Is.Empty);
        Assert.That(group.EffectAttributionSummaries, Is.Empty);
    }

    [Test]
    public void EffectBalance_WeightedLifecycleTotalsAndIndependentMatchCounts()
    {
        using var root = new Root();
        var a = Save(root, winner: 0);
        var b = Save(root, winner: 1);
        var empty = Save(root);
        var ar = Row(0, "Special:Flow", 1, 1, 6, 2, 1, 1);
        var br = Row(0, "Special:Flow", 2, 0, 3, 1, 0, 2);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, new[] { ar }, Origin(0, "flow", ar));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, new[] { br }, Origin(0, "flow", br));
        var group = Analyze(root).Cohorts.Single();
        var m = Effect(group, 0, "Special:Flow");
        Assert.That(m.AvailableMatchCount, Is.EqualTo(3));
        Assert.That(m.ObservedMatchCount, Is.EqualTo(2));
        Assert.That(m.AppliedMatchCount, Is.EqualTo(2));
        Assert.That(m.RefreshedMatchCount, Is.EqualTo(1));
        Assert.That(m.ActivatedMatchCount, Is.EqualTo(2));
        Assert.That(m.TriggeredMatchCount, Is.EqualTo(2));
        Assert.That(m.ConsumedMatchCount, Is.EqualTo(2));
        Assert.That(m.ExpiredMatchCount, Is.EqualTo(1));
        Assert.That(m.RemovedMatchCount, Is.EqualTo(2));
        Assert.That(m.TimesApplied, Is.EqualTo(3));
        Assert.That(m.TimesRefreshed, Is.EqualTo(1));
        Assert.That(m.TimesTriggered, Is.EqualTo(9));
        Assert.That(m.TimesConsumed, Is.EqualTo(3));
        Assert.That(m.TimesExpired, Is.EqualTo(1));
        Assert.That(m.TimesRemoved, Is.EqualTo(3));
        Assert.That(m.TotalActivations, Is.EqualTo(4));
        Assert.That(m.TriggersPerActivation, Is.EqualTo(2.25d));
        Assert.That(m.ConsumptionsPerActivation, Is.EqualTo(0.75d));
        Assert.That(m.ExpirationsPerActivation, Is.EqualTo(0.25d));
        Assert.That(m.RemovalsPerActivation, Is.EqualTo(0.75d));
        Assert.That(m.RefreshShareOfActivations, Is.EqualTo(0.25d));
        Assert.That(m.TriggeredMatchRate.Value, Is.EqualTo(2d / 3).Within(1e-12));
        Assert.That(m.AverageTriggersPerAvailableMatch, Is.EqualTo(3d));
        Assert.That(m.AverageApplicationsPerAvailableMatch, Is.EqualTo(1d));
        Assert.That(m.AverageRefreshesPerAvailableMatch.Value, Is.EqualTo(1d / 3).Within(1e-12));
        Assert.That(m.AverageConsumptionsPerAvailableMatch, Is.EqualTo(1d));
        Assert.That(m.AverageExpirationsPerAvailableMatch.Value, Is.EqualTo(1d / 3).Within(1e-12));
        Assert.That(m.AverageRemovalsPerAvailableMatch, Is.EqualTo(1d));
        Assert.That(m.WinsWhenTriggered, Is.EqualTo(1));
        Assert.That(m.LossesWhenTriggered, Is.EqualTo(1));
        Assert.That(m.TriggeredWinRate, Is.EqualTo(0.5d));
        Assert.That(group.EffectAttributionSummaries.Single().Metrics.TimesTriggered, Is.EqualTo(9));
    }

    [Test]
    public void EffectBalance_ImmediateTriggerHasNoInventedActivationOrTerminalEvents()
    {
        using var root = new Root();
        var c = Save(root);
        var row = Row(1, "Finisher:Dazed", triggered: 4);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { row }, Origin(0, "finisher", row));
        var group = Analyze(root).Cohorts.Single();
        var m = group.EffectSummaries.Single().Metrics;
        Assert.That(m.TotalActivations, Is.Zero);
        Assert.That(m.ActivatedMatchCount, Is.Zero);
        Assert.That(m.TimesTriggered, Is.EqualTo(4));
        Assert.That(m.TimesExpired, Is.Zero);
        Assert.That(m.TimesRemoved, Is.Zero);
        Assert.That(m.TriggersPerActivation, Is.Null);
        Assert.That(m.RefreshShareOfActivations, Is.Null);
        Assert.That(m.TriggeredWinRate, Is.EqualTo(0d));
        var provenance = group.EffectAttributionSummaries.Single();
        Assert.That(provenance.Metrics.TriggeredWinRate, Is.EqualTo(1d));
        Assert.That(provenance.SourcePlayerIndex, Is.Zero);
        Assert.That(provenance.TargetPlayerIndex, Is.EqualTo(1));
    }

    [Test]
    public void EffectBalance_RefreshWithoutApplicationAndMultipleConsumesAreNotProbabilities()
    {
        using var root = new Root();
        var c = Save(root);
        var row = Row(0, "effect", refreshed: 1, triggered: 3, consumed: 2, expired: 1);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { row }, Origin(0, null, row));
        var m = Analyze(root).Cohorts.Single().EffectSummaries.Single().Metrics;
        Assert.That(m.TotalActivations, Is.EqualTo(1));
        Assert.That(m.ActivatedMatchCount, Is.EqualTo(1));
        Assert.That(m.AppliedMatchCount, Is.Zero);
        Assert.That(m.TriggersPerActivation, Is.EqualTo(3d));
        Assert.That(m.ConsumptionsPerActivation, Is.EqualTo(2d));
        Assert.That(m.ExpirationsPerActivation, Is.EqualTo(1d));
    }

    [Test]
    public void EffectBalance_MissingCollectionsAndMissingProvenanceUseDifferentDenominators()
    {
        using var root = new Root();
        var a = Save(root);
        var b = Save(root);
        var c = Save(root);
        Save(root); // present empty primary and provenance
        var row = Row(0, "effect", 1, triggered: 3);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, new[] { row }, Origin(0, "card", row));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, new[] { row }, (AnalyticsStorageWire.Attribution[])null);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, null, Origin(0, "card", row));
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.EffectStatisticsSampleCount, Is.EqualTo(3));
        Assert.That(group.MissingEffectStatisticsCount, Is.EqualTo(1));
        Assert.That(group.EffectAttributionSampleCount, Is.EqualTo(2));
        Assert.That(group.MissingEffectAttributionCount, Is.EqualTo(2));
        Assert.That(group.InconsistentEffectAttributionCount, Is.Zero);
        Assert.That(group.EffectSummaries.Single().Metrics.AverageTriggersPerAvailableMatch, Is.EqualTo(2d));
        Assert.That(group.EffectAttributionSummaries.Single().Metrics.AverageTriggersPerAvailableMatch, Is.EqualTo(1.5d));
    }

    [TestCase("duplicate")]
    [TestCase("mismatch")]
    [TestCase("orphan")]
    [TestCase("empty")]
    [TestCase("missing-row")]
    public void EffectBalance_InconsistentSupplementCannotInflateOrDiluteProvenance(string problem)
    {
        using var root = new Root();
        var good = Save(root);
        var bad = Save(root);
        var row = Row(0, "effect", 1, triggered: 2);
        Rewrite(root, good, AnalyticsStoredCaptureKind.Completed, new[] { row }, Origin(0, "card", row));
        var lot = Row(0, "effect", 2, triggered: 4);
        var extra = Row(1, "extra", 1);
        var primary = new[] { lot };
        AnalyticsStorageWire.Attribution[] origins;
        switch (problem)
        {
            case "duplicate":
                // Even if totals reconcile, duplicate exact keys are ambiguous.
                origins = new[] { Origin(0, "card", row), Origin(0, "card", row) };
                break;
            case "mismatch": origins = new[] { Origin(0, "card", row) }; break;
            case "orphan": origins = new[] { Origin(0, "card", lot), Origin(1, null, extra) }; break;
            case "missing-row":
                primary = new[] { lot, extra };
                origins = new[] { Origin(0, "card", lot) };
                break;
            default: origins = Array.Empty<AnalyticsStorageWire.Attribution>(); break;
        }
        Rewrite(root, bad, AnalyticsStoredCaptureKind.Completed, primary, origins);
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.EffectStatisticsSampleCount, Is.EqualTo(2));
        Assert.That(group.EffectAttributionSampleCount, Is.EqualTo(1));
        Assert.That(group.InconsistentEffectAttributionCount, Is.EqualTo(1));
        Assert.That(group.MissingEffectAttributionCount, Is.Zero);
        Assert.That(Effect(group, 0, "effect").TimesTriggered, Is.EqualTo(6));
        Assert.That(group.EffectAttributionSummaries.Single().Metrics.TimesTriggered, Is.EqualTo(2));
        Assert.That(group.EffectAttributionSummaries.Single().Metrics.AvailableMatchCount, Is.EqualTo(1));
    }

    [TestCase(AnalyticsStoredCaptureKind.Aborted)]
    [TestCase(AnalyticsStoredCaptureKind.Partial)]
    public void EffectBalance_IncompleteCapturesDoNotContribute(AnalyticsStoredCaptureKind kind)
    {
        using var root = new Root();
        var done = Save(root);
        var incomplete = Save(root, kind);
        var row = Row(0, "effect", 1, triggered: 2);
        var more = Row(0, "effect", 3, triggered: 20);
        Rewrite(root, done, AnalyticsStoredCaptureKind.Completed, new[] { row }, Origin(0, "card", row));
        Rewrite(root, incomplete, kind, new[] { more }, Origin(0, "card", more));
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.EffectStatisticsSampleCount, Is.EqualTo(1));
        Assert.That(group.EffectAttributionSampleCount, Is.EqualTo(1));
        Assert.That(group.EffectSummaries.Single().Metrics.TimesTriggered, Is.EqualTo(2));
        Assert.That(group.EffectAttributionSummaries.Single().Metrics.TimesTriggered, Is.EqualTo(2));
    }

    [Test]
    public void EffectBalance_ExactEffectIdentityAndSeatAndCardProvenanceStaySeparate()
    {
        using var root = new Root();
        var capture = Save(root, mirror: true);
        var first = Row(0, "Effect:A", 3, triggered: 6);
        var second = Row(0, "effect:A", triggered: 1);
        var third = Row(1, "Effect:A", triggered: 1);
        Rewrite(root, capture, AnalyticsStoredCaptureKind.Completed, new[] { third, second, first },
            Origin(1, null, third), Origin(1, null, Row(0, "Effect:A", 1, triggered: 2)),
            Origin(0, "card", Row(0, "Effect:A", 1, triggered: 2)),
            Origin(0, "Card", Row(0, "Effect:A", 1, triggered: 2)),
            Origin(0, "Card", second));
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.EffectSummaries.Select(x => (x.TargetPlayerIndex, x.EffectId)),
            Is.EqualTo(new[] { (0, "Effect:A"), (0, "effect:A"), (1, "Effect:A") }));
        Assert.That(group.EffectAttributionSummaries.Select(x =>
            (x.TargetPlayerIndex, x.EffectId, x.SourcePlayerIndex, x.SourceCardId)),
            Is.EqualTo(new[] { (0, "Effect:A", 0, "Card"), (0, "Effect:A", 0, "card"),
                (0, "Effect:A", 1, (string)null), (0, "effect:A", 0, "Card"), (1, "Effect:A", 1, (string)null) }));
        Assert.That(group.EffectAttributionSummaries.Count(x => !x.HasSourceCard), Is.EqualTo(2));
        Assert.That(group.EffectSummaries.Sum(x => x.Metrics.TimesTriggered),
            Is.EqualTo(group.EffectAttributionSummaries.Sum(x => x.Metrics.TimesTriggered)));
        Assert.That(group.EffectSummaries.First().Metrics.TriggeredWinRateDenominator, Is.EqualTo(1));
    }

    [Test]
    public void EffectBalance_MultipleSourcesDoNotMultiplyTargetWinSample()
    {
        using var root = new Root();
        var c = Save(root, winner: 1);
        var row = Row(1, "effect", triggered: 5);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { row },
            Origin(0, "a", Row(1, "effect", triggered: 2)),
            Origin(1, "b", Row(1, "effect", triggered: 3)));
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.EffectSummaries.Single().Metrics.WinsWhenTriggered, Is.EqualTo(1));
        Assert.That(group.EffectAttributionSummaries[0].Metrics.LossesWhenTriggered, Is.EqualTo(1));
        Assert.That(group.EffectAttributionSummaries[1].Metrics.WinsWhenTriggered, Is.EqualTo(1));
    }

    [Test]
    public void EffectBalance_ZeroRowIsEvidenceOfPresenceNotOfTriggerOrWin()
    {
        using var root = new Root();
        var c = Save(root);
        var row = Row(0, "effect");
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { row }, Origin(0, null, row));
        var group = Analyze(root).Cohorts.Single();
        var m = group.EffectSummaries.Single().Metrics;
        Assert.That(m.ObservedMatchCount, Is.EqualTo(1));
        Assert.That(m.TriggeredMatchCount, Is.Zero);
        Assert.That(m.TriggeredWinRate, Is.Null);
        Assert.That(m.TriggersPerActivation, Is.Null);
        Assert.That(m.TriggeredMatchRate, Is.EqualTo(0d));
        Assert.That(group.EffectAttributionSummaries.Single().Metrics.ObservedMatchCount, Is.EqualTo(1));
    }

    [Test]
    public void EffectBalance_LongCountersPreserveLargePerMatchTotals()
    {
        using var root = new Root();
        foreach (var c in new[] { Save(root), Save(root) })
        {
            var row = Row(0, "effect", int.MaxValue, triggered: int.MaxValue);
            Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { row }, Origin(0, "card", row));
        }
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.EffectSummaries.Single().Metrics.TimesApplied, Is.EqualTo(2L * int.MaxValue));
        Assert.That(group.EffectAttributionSummaries.Single().Metrics.TimesTriggered, Is.EqualTo(2L * int.MaxValue));
    }

    [Test]
    public void EffectBalance_CohortsAndQueryDoNotMixRevisions()
    {
        using var root = new Root();
        var a = Save(root, version: "a");
        var b = Save(root, version: "b");
        Save(root, AnalyticsStoredCaptureKind.Aborted, version: "c");
        var ra = Row(0, "effect", 1);
        var rb = Row(0, "effect", 2);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, new[] { ra }, Origin(0, null, ra));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, new[] { rb }, Origin(0, null, rb));
        var groups = Analyze(root, new AnalyticsRecordQuery(kind: AnalyticsStoredCaptureKind.Completed)).Cohorts;
        Assert.That(groups.Count, Is.EqualTo(2));
        Assert.That(groups.Select(x => x.EffectSummaries.Single().Metrics.TimesApplied), Is.EqualTo(new long[] { 1, 2 }));
        Assert.That(groups.Select(x => x.EffectAttributionSummaries.Single().Metrics.TimesApplied), Is.EqualTo(new long[] { 1, 2 }));
    }

    [Test]
    public void EffectBalance_ExcludedCaptureDoesNotExposeEffectRows()
    {
        using var root = new Root();
        var c = Save(root, version: AnalyticsRecorder.UnspecifiedVersion);
        var row = Row(0, "effect", 1);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { row }, Origin(0, null, row));
        var report = Analyze(root);
        Assert.That(report.Cohorts, Is.Empty);
        Assert.That(report.ExcludedCaptureCount, Is.EqualTo(1));
    }

    [Test]
    public void EffectBalance_DuplicateIdentityAndCorruptionRespectDiscoveryPolicy()
    {
        using var root = new Root();
        var good = Save(root);
        var duplicate = Save(root);
        var corrupt = Save(root);
        var row = Row(0, "effect", 1);
        Rewrite(root, good, AnalyticsStoredCaptureKind.Completed, new[] { row }, Origin(0, null, row));
        Rewrite(root, duplicate, AnalyticsStoredCaptureKind.Completed, new[] { row }, Origin(0, null, row));
        string path = PathFor(root, duplicate, AnalyticsStoredCaptureKind.Completed);
        File.Copy(path, Path.Combine(Path.GetDirectoryName(path), duplicate.MatchId.ToString("D") + ".json"));
        File.WriteAllText(PathFor(root, corrupt, AnalyticsStoredCaptureKind.Completed), "{bad");
        var strict = root.Analyzer().Analyze();
        Assert.That(strict.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.InvalidStoredRecords));
        Assert.That(strict.Cohorts, Is.Empty);
        var valid = Analyze(root, skipInvalid: true);
        Assert.That(valid.SkippedInvalidRecords, Is.True);
        var group = valid.Cohorts.Single();
        Assert.That(group.EffectSummaries.Single().Metrics.TimesApplied, Is.EqualTo(1));
        Assert.That(group.EffectAttributionSummaries.Single().Metrics.TimesApplied, Is.EqualTo(1));
    }

    [Test]
    public void EffectBalance_ImmutableDeterministicAndReadOnly()
    {
        using var root = new Root();
        var capture = Save(root);
        var a = Row(0, "Z", 1);
        var b = Row(0, "a", 1);
        Rewrite(root, capture, AnalyticsStoredCaptureKind.Completed, new[] { b, a },
            Origin(0, "a", b), Origin(0, "Z", a));
        var paths = Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories);
        var data = paths.Select(File.ReadAllBytes).ToArray();
        var first = Analyze(root).Cohorts.Single();
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            var second = Analyze(root).Cohorts.Single();
            Assert.That(second.EffectSummaries.Select(x => x.EffectId), Is.EqualTo(new[] { "Z", "a" }));
            Assert.That(second.EffectAttributionSummaries.Select(x => x.SourceCardId), Is.EqualTo(new[] { "Z", "a" }));
        }
        finally { CultureInfo.CurrentCulture = prior; }
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)first.EffectSummaries).Clear());
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)first.EffectAttributionSummaries).Clear());
        Assert.That(Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories), Is.EquivalentTo(paths));
        for (int i = 0; i < paths.Length; i++) Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(data[i]));
    }

    [Test]
    public void EffectBalance_DisabledReportingDoesNotExposeEffects()
    {
        using var root = new Root();
        Save(root);
        var result = root.Analyzer(false).Analyze();
        Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Disabled));
        Assert.That(result.Cohorts, Is.Empty);
        Assert.That(result.Issues, Is.Empty);
    }
}
