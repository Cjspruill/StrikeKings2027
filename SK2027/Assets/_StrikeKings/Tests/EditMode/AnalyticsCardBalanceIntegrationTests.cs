using System;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsCardBalanceIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class Root : IDisposable
    {
        public string PathName { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-CardBalance-" + Guid.NewGuid().ToString("N"));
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

    private static AnalyticsStorageWire.CardStats Row(int seat, string id, int drawn = 0,
        int played = 0, int discarded = 0, int resolved = 0, int attempted = 0,
        int landed = 0, int damage = 0, int energy = 0) =>
        new AnalyticsStorageWire.CardStats
        {
            PlayerIndex = seat, CardId = id, TimesDrawn = drawn, TimesPlayed = played,
            TimesDiscarded = discarded, TimesResolved = resolved, AttacksAttempted = attempted,
            AttacksLanded = landed, AttacksMissed = attempted - landed, DamageDealt = damage,
            EnergySpent = energy
        };

    // Controlled historical fixtures only. Use the validated storage wire
    // and omit the legacy full record for synthetic counter/availability
    // cases; normal full records are tested separately.
    private static void Rewrite(Root root, AnalyticsCaptureClosure capture, AnalyticsStoredCaptureKind kind,
        params AnalyticsStorageWire.CardStats[] rows)
    {
        var wire = AnalyticsStorageWire.Envelope.From(capture);
        wire.CardStatistics = rows;
        if (kind == AnalyticsStoredCaptureKind.Completed)
        {
            wire.EffectStatistics = null;
            wire.FinalizedMatch.RecordAvailability = AnalyticsCompletedRecordAvailability.MissingStatistics.ToString();
            wire.FinalizedMatch.RecordSchemaVersion = null;
        }
        Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), wire.ToCapture(), out string json), Is.True);
        File.WriteAllText(PathFor(root, capture, kind), json);
    }

    private static AnalyticsBalanceAnalysisResult Analyze(Root root, AnalyticsRecordQuery query = null,
        bool skipInvalid = false)
    {
        var report = root.Analyzer().Analyze(query, skipInvalid);
        Assert.That(report.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
        foreach (var cohort in report.Cohorts)
        {
            Assert.That(cohort.CardStatisticsSampleCount + cohort.MissingCardStatisticsCount,
                Is.EqualTo(cohort.CompletedCount));
            Assert.That(cohort.CardSummaries.Select(x => (x.PlayerIndex, x.CardId)).Distinct().Count(),
                Is.EqualTo(cohort.CardSummaries.Count));
            foreach (var row in cohort.CardSummaries)
            {
                Assert.That(row.AvailableMatchCount, Is.EqualTo(cohort.CardStatisticsSampleCount));
                Assert.That(row.ObservedMatchCount, Is.InRange(1, row.AvailableMatchCount));
                Assert.That(row.PlayedMatchCount, Is.LessThanOrEqualTo(row.ObservedMatchCount));
                Assert.That(row.DrawnMatchCount, Is.LessThanOrEqualTo(row.ObservedMatchCount));
                Assert.That(row.PlayedWinRateDenominator, Is.EqualTo(row.PlayedMatchCount));
                Assert.That(row.AttacksLanded + row.AttacksMissed, Is.EqualTo(row.AttacksAttempted));
            }
        }
        return report;
    }

    private static AnalyticsBalanceCardSummary Card(AnalyticsBalanceCohort cohort, int seat, string id) =>
        cohort.CardSummaries.Single(x => x.PlayerIndex == seat && x.CardId == id);

    [Test]
    public void CardBalance_ActualStoredRowsPreserveAllCountersAndSeatMetadata()
    {
        using var root = new Root();
        var capture = Save(root);
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.CardStatisticsSampleCount, Is.EqualTo(1));
        Assert.That(group.CardSummaries.Count, Is.EqualTo(capture.CardStatistics.Count));
        Assert.That(group.CardSummaries, Is.Not.Empty);
        foreach (var s in capture.CardStatistics.Records)
        {
            var m = Card(group, s.PlayerIndex, s.CardId);
            var p = s.PlayerIndex == 0 ? capture.Metadata.PlayerOne : capture.Metadata.PlayerTwo;
            Assert.That(m.FighterId, Is.EqualTo(p.FighterId));
            Assert.That(m.ControllerType, Is.EqualTo(p.ControllerType));
            Assert.That(m.AIDifficulty, Is.EqualTo(p.AIDifficulty));
            Assert.That(m.IsOpeningSeat, Is.EqualTo(s.PlayerIndex == capture.StartInfo.OpeningPlayerIndex));
            Assert.That(m.ObservedMatchCount, Is.EqualTo(1));
            Assert.That(m.TimesDrawn, Is.EqualTo(s.TimesDrawn));
            Assert.That(m.TimesPlayed, Is.EqualTo(s.TimesPlayed));
            Assert.That(m.TimesDiscarded, Is.EqualTo(s.TimesDiscarded));
            Assert.That(m.TimesResolved, Is.EqualTo(s.TimesResolved));
            Assert.That(m.AttacksAttempted, Is.EqualTo(s.AttacksAttempted));
            Assert.That(m.AttacksLanded, Is.EqualTo(s.AttacksLanded));
            Assert.That(m.AttacksMissed, Is.EqualTo(s.AttacksMissed));
            Assert.That(m.DamageDealt, Is.EqualTo(s.DamageDealt));
            Assert.That(m.EnergySpent, Is.EqualTo(s.EnergySpent));
        }
    }

    [Test]
    public void CardBalance_WeightedTotalsAndMatchCountsUseTheirOwnDenominators()
    {
        using var root = new Root();
        var a = Save(root, winner: 0);
        var b = Save(root, winner: 1);
        var absent = Save(root);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 2, 2, 2, 2, 2, 1, 6, 3));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 8, 8, 8, 8, 8, 6, 18, 5));
        Rewrite(root, absent, AnalyticsStoredCaptureKind.Completed);
        var group = Analyze(root).Cohorts.Single();
        var card = Card(group, 0, "card-test");
        Assert.That(group.CompletedWithFullRecordCount, Is.Zero);
        Assert.That(group.CardStatisticsSampleCount, Is.EqualTo(3));
        Assert.That(card.ObservedMatchCount, Is.EqualTo(2));
        Assert.That(card.DrawnMatchCount, Is.EqualTo(2));
        Assert.That(card.PlayedMatchCount, Is.EqualTo(2));
        Assert.That(card.DiscardedMatchCount, Is.EqualTo(2));
        Assert.That(card.ResolvedMatchCount, Is.EqualTo(2));
        Assert.That(card.AttemptedMatchCount, Is.EqualTo(2));
        Assert.That(card.TimesDrawn, Is.EqualTo(10));
        Assert.That(card.TimesPlayed, Is.EqualTo(10));
        Assert.That(card.TimesDiscarded, Is.EqualTo(10));
        Assert.That(card.TimesResolved, Is.EqualTo(10));
        Assert.That(card.AttacksAttempted, Is.EqualTo(10));
        Assert.That(card.AttacksLanded, Is.EqualTo(7));
        Assert.That(card.AttacksMissed, Is.EqualTo(3));
        Assert.That(card.DamageDealt, Is.EqualTo(24));
        Assert.That(card.EnergySpent, Is.EqualTo(8));
        Assert.That(card.DrawnMatchRate.Value, Is.EqualTo(2d / 3).Within(1e-12));
        Assert.That(card.PlayedMatchRate.Value, Is.EqualTo(2d / 3).Within(1e-12));
        Assert.That(card.ResolvedMatchRate.Value, Is.EqualTo(2d / 3).Within(1e-12));
        Assert.That(card.AverageDrawsPerAvailableMatch.Value, Is.EqualTo(10d / 3).Within(1e-12));
        Assert.That(card.AveragePlaysPerAvailableMatch.Value, Is.EqualTo(10d / 3).Within(1e-12));
        Assert.That(card.AverageDiscardsPerAvailableMatch.Value, Is.EqualTo(10d / 3).Within(1e-12));
        Assert.That(card.AverageResolutionsPerAvailableMatch.Value, Is.EqualTo(10d / 3).Within(1e-12));
        Assert.That(card.AverageDamagePerAvailableMatch, Is.EqualTo(8d));
        Assert.That(card.AverageEnergyPerAvailableMatch.Value, Is.EqualTo(8d / 3).Within(1e-12));
        Assert.That(card.ContactRateDenominator, Is.EqualTo(10));
        Assert.That(card.ContactRate.Value, Is.EqualTo(0.7d).Within(1e-12));
        Assert.That(card.MissRate.Value, Is.EqualTo(0.3d).Within(1e-12));
        Assert.That(card.AverageDamagePerRecordedAttempt.Value, Is.EqualTo(2.4d).Within(1e-12));
        Assert.That(card.AverageDamagePerRecordedContact.Value, Is.EqualTo(24d / 7).Within(1e-12));
        Assert.That(card.DamagePerEnergySpent, Is.EqualTo(3d));
        Assert.That(card.WinsWhenPlayed, Is.EqualTo(1));
        Assert.That(card.LossesWhenPlayed, Is.EqualTo(1));
        Assert.That(card.PlayedWinRate, Is.EqualTo(0.5d));
    }

    [Test]
    public void CardBalance_MissingCollectionDoesNotCountAsEmptyOrDiluteMeans()
    {
        using var root = new Root();
        var a = Save(root);
        var b = Save(root);
        var c = Save(root);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 4, 2));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, (AnalyticsStorageWire.CardStats[])null);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed);
        var group = Analyze(root).Cohorts.Single();
        var row = Card(group, 0, "card-test");
        Assert.That(group.CompletedCount, Is.EqualTo(3));
        Assert.That(group.CardStatisticsSampleCount, Is.EqualTo(2));
        Assert.That(group.MissingCardStatisticsCount, Is.EqualTo(1));
        Assert.That(row.AverageDrawsPerAvailableMatch, Is.EqualTo(2d));
        Assert.That(row.PlayedMatchRate, Is.EqualTo(0.5d));
        Assert.That(row.PlayedWinRateDenominator, Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CardBalance_EmptyAndMissingCollectionsDoNotInventCardRows(bool missing)
    {
        using var root = new Root();
        var c = Save(root);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed,
            missing ? null : Array.Empty<AnalyticsStorageWire.CardStats>());
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.CardSummaries, Is.Empty);
        Assert.That(group.CardStatisticsSampleCount, Is.EqualTo(missing ? 0 : 1));
        Assert.That(group.MissingCardStatisticsCount, Is.EqualTo(missing ? 1 : 0));
    }

    [TestCase(AnalyticsStoredCaptureKind.Aborted)]
    [TestCase(AnalyticsStoredCaptureKind.Partial)]
    public void CardBalance_IncompleteCaptureStatisticsAreNeverUsed(AnalyticsStoredCaptureKind kind)
    {
        using var root = new Root();
        var ended = Save(root);
        var partial = Save(root, kind);
        Rewrite(root, ended, AnalyticsStoredCaptureKind.Completed, Row(0, "completed-only", 1, 1, 1, 1, 1, 1, 4, 1));
        Rewrite(root, partial, kind, Row(0, "completed-only", 20, 20, 20, 20, 20, 20, 100, 20),
            Row(1, "incomplete-only", 20, 20));
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.CardStatisticsSampleCount, Is.EqualTo(1));
        Assert.That(group.CardSummaries.Count, Is.EqualTo(1));
        var card = group.CardSummaries.Single();
        Assert.That(card.CardId, Is.EqualTo("completed-only"));
        Assert.That(card.TimesPlayed, Is.EqualTo(1));
        Assert.That(card.DamageDealt, Is.EqualTo(4));
    }

    [Test]
    public void CardBalance_PresentZeroRowIsNotAnObservedPlayOrAttempt()
    {
        using var root = new Root();
        var c = Save(root);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, Row(0, "zero"));
        var card = Analyze(root).Cohorts.Single().CardSummaries.Single();
        Assert.That(card.ObservedMatchCount, Is.EqualTo(1));
        Assert.That(card.PlayedMatchCount, Is.Zero);
        Assert.That(card.DrawnMatchRate, Is.EqualTo(0d));
        Assert.That(card.PlayedMatchRate, Is.EqualTo(0d));
        Assert.That(card.PlayedWinRate, Is.Null);
        Assert.That(card.ContactRate, Is.Null);
        Assert.That(card.MissRate, Is.Null);
        Assert.That(card.AverageDamagePerRecordedAttempt, Is.Null);
        Assert.That(card.AverageDamagePerRecordedContact, Is.Null);
        Assert.That(card.DamagePerEnergySpent, Is.Null);
        Assert.That(card.PlaysPerDraw, Is.Null);
        Assert.That(card.ResolutionsPerPlay, Is.Null);
    }

    [TestCase(0, 0d)]
    [TestCase(5, 1d)]
    public void CardBalance_ZeroAndFullContactAreDefinedForObservedAttempts(int landed, double rate)
    {
        using var root = new Root();
        var c = Save(root);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 5, 5, 5, 5, 5, landed));
        var card = Analyze(root).Cohorts.Single().CardSummaries.Single();
        Assert.That(card.ContactRate, Is.EqualTo(rate));
        Assert.That(card.MissRate, Is.EqualTo(1d - rate));
        Assert.That(card.AverageDamagePerRecordedAttempt, Is.EqualTo(0d));
        Assert.That(card.DamagePerEnergySpent, Is.Null);
    }

    [Test]
    public void CardBalance_MultiplePlaysInOneMatchDoNotMultiplyWinSamples()
    {
        using var root = new Root();
        var a = Save(root, winner: 0);
        var b = Save(root, winner: 1);
        var c = Save(root, winner: 1);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 2, 5, 5, 2, 2, 1));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 1, 1));
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 3));
        var card = Analyze(root).Cohorts.Single().CardSummaries.Single();
        Assert.That(card.TimesPlayed, Is.EqualTo(6));
        Assert.That(card.DrawnMatchCount, Is.EqualTo(3));
        Assert.That(card.PlayedMatchCount, Is.EqualTo(2));
        Assert.That(card.WinsWhenPlayed, Is.EqualTo(1));
        Assert.That(card.LossesWhenPlayed, Is.EqualTo(1));
        Assert.That(card.PlayedWinRate, Is.EqualTo(0.5d));
        Assert.That(card.ResolutionsPerPlay.Value, Is.EqualTo(2d / 6d).Within(1e-12));
    }

    [Test]
    public void CardBalance_LifecycleRatiosDoNotPretendRetrievalIsDrawing()
    {
        using var root = new Root();
        var c = Save(root);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 1, 3, 3, 2));
        var card = Analyze(root).Cohorts.Single().CardSummaries.Single();
        Assert.That(card.PlaysPerDraw, Is.EqualTo(3d));
        Assert.That(card.ResolutionsPerPlay.Value, Is.EqualTo(2d / 3).Within(1e-12));
        Assert.That(card.PlayedMatchRate, Is.EqualTo(1d));
    }

    [Test]
    public void CardBalance_PaidCanceledOrSpecialCardDoesNotInventAttackContact()
    {
        using var root = new Root();
        var c = Save(root);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed,
            Row(0, "canceled", 1, 1, 1, energy: 2), Row(0, "now-or-never", 1, 1, 1, 1, energy: 6));
        var group = Analyze(root).Cohorts.Single();
        foreach (var id in new[] { "canceled", "now-or-never" })
        {
            var card = Card(group, 0, id);
            Assert.That(card.EnergySpent, Is.GreaterThan(0));
            Assert.That(card.AttacksAttempted, Is.Zero);
            Assert.That(card.ContactRate, Is.Null);
            Assert.That(card.AverageDamagePerRecordedAttempt, Is.Null);
            Assert.That(card.DamagePerEnergySpent, Is.EqualTo(0d));
            Assert.That(card.PlayedWinRate, Is.EqualTo(1d));
        }
    }

    [Test]
    public void CardBalance_MirrorAndExactCaseIdentifiersRemainSeparate()
    {
        using var root = new Root();
        var c = Save(root, mirror: true);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed,
            Row(1, "card", 4, 1), Row(0, "card", 3, 1), Row(0, "Card", 2, 1));
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.CardSummaries.Select(x => (x.PlayerIndex, x.CardId)),
            Is.EqualTo(new[] { (0, "Card"), (0, "card"), (1, "card") }));
        Assert.That(Card(group, 0, "card").WinsWhenPlayed, Is.EqualTo(1));
        Assert.That(Card(group, 1, "card").LossesWhenPlayed, Is.EqualTo(1));
        Assert.That(Card(group, 0, "Card").TimesDrawn, Is.EqualTo(2));
    }

    [Test]
    public void CardBalance_RevisionsAndQuerySelectionDoNotMix()
    {
        using var root = new Root();
        var a = Save(root, version: "a");
        var b = Save(root, version: "b");
        Save(root, AnalyticsStoredCaptureKind.Aborted, version: "c");
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 1, 1));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 7, 7));
        var groups = Analyze(root, new AnalyticsRecordQuery(kind: AnalyticsStoredCaptureKind.Completed)).Cohorts;
        Assert.That(groups.Count, Is.EqualTo(2));
        Assert.That(groups.Select(x => x.CardSummaries.Single().TimesPlayed), Is.EqualTo(new long[] { 1, 7 }));
    }

    [Test]
    public void CardBalance_LongCountersAggregateWithoutIntOverflow()
    {
        using var root = new Root();
        foreach (var c in new[] { Save(root), Save(root) })
            Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", int.MaxValue,
                int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue - 1,
                int.MaxValue, int.MaxValue));
        var card = Analyze(root).Cohorts.Single().CardSummaries.Single();
        Assert.That(card.TimesPlayed, Is.EqualTo(2L * int.MaxValue));
        Assert.That(card.AttacksAttempted, Is.EqualTo(2L * int.MaxValue));
        Assert.That(card.AttacksMissed, Is.EqualTo(2L));
        Assert.That(card.DamageDealt, Is.EqualTo(2L * int.MaxValue));
        Assert.That(card.EnergySpent, Is.EqualTo(2L * int.MaxValue));
    }

    [Test]
    public void CardBalance_ExcludedCaptureDoesNotProduceCardEvidence()
    {
        using var root = new Root();
        var c = Save(root, version: AnalyticsRecorder.UnspecifiedVersion);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, Row(0, "excluded", 1, 1));
        var report = Analyze(root);
        Assert.That(report.Cohorts, Is.Empty);
        Assert.That(report.ExcludedCaptureCount, Is.EqualTo(1));
    }

    [Test]
    public void CardBalance_InvalidAndDuplicateRecordsCannotInflateCounts()
    {
        using var root = new Root();
        var good = Save(root);
        var duplicate = Save(root);
        var corrupt = Save(root);
        Rewrite(root, good, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 1, 1));
        Rewrite(root, duplicate, AnalyticsStoredCaptureKind.Completed, Row(0, "card-test", 10, 10));
        string path = PathFor(root, duplicate, AnalyticsStoredCaptureKind.Completed);
        File.Copy(path, Path.Combine(Path.GetDirectoryName(path), duplicate.MatchId.ToString("D") + ".json"));
        File.WriteAllText(PathFor(root, corrupt, AnalyticsStoredCaptureKind.Completed), "{bad");
        var strict = root.Analyzer().Analyze();
        Assert.That(strict.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.InvalidStoredRecords));
        Assert.That(strict.Cohorts, Is.Empty);
        var validOnly = Analyze(root, skipInvalid: true);
        Assert.That(validOnly.SkippedInvalidRecords, Is.True);
        var card = validOnly.Cohorts.Single().CardSummaries.Single();
        Assert.That(card.AvailableMatchCount, Is.EqualTo(1));
        Assert.That(card.TimesPlayed, Is.EqualTo(1));
        Assert.That(card.PlayedWinRateDenominator, Is.EqualTo(1));
    }

    [Test]
    public void CardBalance_ReadOnlyAndOrdinalDeterministicAcrossCultures()
    {
        using var root = new Root();
        var c = Save(root);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed,
            Row(1, "z", 1, 1), Row(0, "a", 1, 1), Row(0, "A", 1, 1));
        var paths = Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories);
        var bytes = paths.Select(File.ReadAllBytes).ToArray();
        var first = Analyze(root).Cohorts.Single();
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            var second = Analyze(root).Cohorts.Single();
            Assert.That(second.CardSummaries.Select(x => (x.PlayerIndex, x.CardId)),
                Is.EqualTo(first.CardSummaries.Select(x => (x.PlayerIndex, x.CardId))));
        }
        finally { CultureInfo.CurrentCulture = prior; }
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)first.CardSummaries).Clear());
        Assert.That(Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories), Is.EquivalentTo(paths));
        for (int i = 0; i < paths.Length; i++) Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(bytes[i]));
    }

    [Test]
    public void CardBalance_DisabledReportingDoesNotExposeCardSummaries()
    {
        using var root = new Root();
        Save(root);
        var result = root.Analyzer(false).Analyze();
        Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Disabled));
        Assert.That(result.Cohorts, Is.Empty);
        Assert.That(result.Issues, Is.Empty);
    }
}
