using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsParticipantBalanceIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class Root : IDisposable
    {
        public string PathName { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-ParticipantBalance-" + Guid.NewGuid().ToString("N"));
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
        bool pve = false, int humanSeat = 0, bool initialize = true)
    {
        using var catalog = new EffectCatalogTestFixture();
        var settings = CreateSettings("Abraxas", mirror ? "Abraxas" : "Bones",
            pve ? MatchMode.PlayerVsAI : MatchMode.LocalPlayerVsPlayer, 123);
        using var c = pve ? MatchController.CreateReactionAware(new MatchSettings(settings.Mode,
            MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, settings.Seed, settings.CardDatabase,
            settings.PlayerOneFighter, settings.PlayerTwoFighter, settings.ReactionClaimDurationSeconds,
            catalog.Catalog)) : MatchController.Create(settings);
        using var r = new AnalyticsRecorder(Policy(), version, "rules-test");
        Assert.That(r.TryAttach(c), Is.True);
        if (initialize)
        {
            Assert.That(c.InitializeMatch().Success, Is.True);
            if (pve)
            {
                var host = humanSeat == -1 ? MatchDecisionHost.CreateDevelopmentBatch(c) :
                    new MatchDecisionHost(c, new LocalInputRouter(c,
                        humanSeat == 0 ? c.PlayerOne.PlayerId : c.PlayerTwo.PlayerId,
                        LocalInputDevice.KeyboardMouse));
                Assert.That(r.TryInitializeParticipants(host), Is.True);
            }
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

    private static AnalyticsBalanceAnalysisResult Analyze(Root root, AnalyticsRecordQuery query = null,
        bool skipInvalid = false)
    {
        var result = root.Analyzer().Analyze(query, skipInvalid);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
        foreach (var g in result.Cohorts)
        {
            Assert.That(g.ParticipantSummaries.Count, Is.EqualTo(2));
            var one = g.ParticipantSummaries[0];
            var two = g.ParticipantSummaries[1];
            Assert.That(one.PlayerIndex, Is.Zero);
            Assert.That(two.PlayerIndex, Is.EqualTo(1));
            Assert.That(one.IsOpeningSeat, Is.Not.EqualTo(two.IsOpeningSeat));
            Assert.That(one.Metrics.Wins, Is.EqualTo(g.PlayerOneWins));
            Assert.That(two.Metrics.Wins, Is.EqualTo(g.PlayerTwoWins));
            Assert.That(one.Metrics.Losses, Is.EqualTo(g.PlayerTwoWins));
            Assert.That(two.Metrics.Losses, Is.EqualTo(g.PlayerOneWins));
            foreach (var row in g.ParticipantSummaries)
            {
                Assert.That(row.Metrics.CaptureAppearances, Is.EqualTo(g.CaptureCount));
                Assert.That(row.Metrics.CompletedAppearances, Is.EqualTo(g.CompletedCount));
                Assert.That(row.Metrics.AbortedAppearances, Is.EqualTo(g.AbortedCount));
                Assert.That(row.Metrics.PartialAppearances, Is.EqualTo(g.PartialCount));
                Assert.That(row.Metrics.WinRateDenominator, Is.EqualTo(g.WinRateDenominator));
            }
            Assert.That(g.FighterSummaries.Sum(x => x.Metrics.CaptureAppearances), Is.EqualTo(2L * g.CaptureCount));
            Assert.That(g.FighterSummaries.Sum(x => x.Metrics.WinRateDenominator), Is.EqualTo(2L * g.WinRateDenominator));
            Assert.That(g.FighterSummaries.Sum(x => x.Metrics.StatisticsSampleCount),
                Is.EqualTo(g.ParticipantSummaries.Sum(x => x.Metrics.StatisticsSampleCount)));
        }
        return result;
    }

    private static string RecordPath(Root root, AnalyticsCaptureClosure c, AnalyticsStoredCaptureKind kind)
    {
        string folder = kind == AnalyticsStoredCaptureKind.Completed ? AnalyticsLocalStorage.CompletedDirectory :
            kind == AnalyticsStoredCaptureKind.Aborted ? AnalyticsLocalStorage.AbortedDirectory :
            AnalyticsLocalStorage.PartialDirectory;
        return Path.Combine(root.PathName, folder, c.MatchId.ToString("N") + ".json");
    }

    // Fixture only: create controlled counter evidence through the same
    // v1 wire validation and on-disk decode used by actual analysis.
    private static void Rewrite(Root root, AnalyticsCaptureClosure original, AnalyticsStoredCaptureKind kind,
        Action<AnalyticsStorageWire.Envelope> update)
    {
        var wire = AnalyticsStorageWire.Envelope.From(original);
        update(wire);
        // Keep artificial counter fixtures independent of the legacy
        // all-collections contract; the actual-gameplay tests cover it.
        if (kind == AnalyticsStoredCaptureKind.Completed)
        {
            wire.CardStatistics = null;
            wire.FinalizedMatch.RecordAvailability = AnalyticsCompletedRecordAvailability.MissingStatistics.ToString();
            wire.FinalizedMatch.RecordSchemaVersion = null;
        }
        Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), wire.ToCapture(), out string json), Is.True);
        File.WriteAllText(RecordPath(root, original, kind), json);
    }

    private static void SetStatistics(AnalyticsStorageWire.ParticipantStats row, int attempted, int landed,
        int durability, int energy, int dealt, int received, int gained, int spent, int drawn,
        int discarded, int refreshes)
    {
        row.AttacksAttempted = attempted;
        row.AttacksLanded = landed;
        row.AttacksMissed = attempted - landed;
        row.FinalDurability = durability;
        row.FinalEnergy = energy;
        row.DamageDealt = dealt;
        row.DamageReceived = received;
        row.EnergyGained = gained;
        row.EnergySpent = spent;
        row.CardsDrawn = drawn;
        row.CardsDiscarded = discarded;
        row.DeckRefreshes = refreshes;
    }

    private static void AssertActual(AnalyticsBalanceParticipantMetrics m, AnalyticsParticipantStatistics s)
    {
        Assert.That(m.StatisticsSampleCount, Is.EqualTo(1));
        Assert.That(m.TotalFinalDurability, Is.EqualTo(s.FinalDurability));
        Assert.That(m.TotalFinalEnergy, Is.EqualTo(s.FinalEnergy));
        Assert.That(m.AttacksAttempted, Is.EqualTo(s.AttacksAttempted));
        Assert.That(m.AttacksLanded, Is.EqualTo(s.AttacksLanded));
        Assert.That(m.AttacksMissed, Is.EqualTo(s.AttacksMissed));
        Assert.That(m.DamageDealt, Is.EqualTo(s.DamageDealt));
        Assert.That(m.DamageReceived, Is.EqualTo(s.DamageReceived));
        Assert.That(m.EnergyGained, Is.EqualTo(s.EnergyGained));
        Assert.That(m.EnergySpent, Is.EqualTo(s.EnergySpent));
        Assert.That(m.CardsDrawn, Is.EqualTo(s.CardsDrawn));
        Assert.That(m.CardsDiscarded, Is.EqualTo(s.CardsDiscarded));
        Assert.That(m.DeckRefreshes, Is.EqualTo(s.DeckRefreshes));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ParticipantBalance_ActualGameplayStatisticsAndOutcomeReachCorrectSeats(int winner)
    {
        using var root = new Root();
        var c = Save(root, winner: winner);
        var cohort = Analyze(root).Cohorts.Single();
        AssertActual(cohort.ParticipantSummaries[0].Metrics, c.PlayerOneStatistics);
        AssertActual(cohort.ParticipantSummaries[1].Metrics, c.PlayerTwoStatistics);
        var winning = cohort.ParticipantSummaries[winner].Metrics;
        var losing = cohort.ParticipantSummaries[1 - winner].Metrics;
        Assert.That(winning.WinRate, Is.EqualTo(1d));
        Assert.That(losing.WinRate, Is.EqualTo(0d));
        Assert.That(winning.WinnerStatisticsSampleCount, Is.EqualTo(1));
        Assert.That(losing.LoserStatisticsSampleCount, Is.EqualTo(1));
        Assert.That(winning.AverageWinnerFinalDurability, Is.EqualTo((double)winning.TotalFinalDurability));
        Assert.That(losing.AverageLoserFinalDurability, Is.EqualTo((double)losing.TotalFinalDurability));
        Assert.That(winning.AverageLoserFinalDurability, Is.Null);
        Assert.That(losing.AverageWinnerFinalDurability, Is.Null);
    }

    [Test]
    public void ParticipantBalance_LabelsAndNonMirrorRollupsPreserveSeatConfiguration()
    {
        using var root = new Root();
        var c = Save(root);
        var cohort = Analyze(root).Cohorts.Single();
        for (int seat = 0; seat < 2; seat++)
        {
            var row = cohort.ParticipantSummaries[seat];
            var meta = seat == 0 ? c.Metadata.PlayerOne : c.Metadata.PlayerTwo;
            Assert.That(row.FighterId, Is.EqualTo(meta.FighterId));
            Assert.That(row.ControllerType, Is.EqualTo(meta.ControllerType));
            Assert.That(row.AIDifficulty, Is.EqualTo(meta.AIDifficulty));
            Assert.That(row.StartingDurability, Is.EqualTo(meta.StartingDurability));
            Assert.That(row.IsOpeningSeat, Is.EqualTo(c.StartInfo.OpeningPlayerIndex == seat));
            var fighter = cohort.FighterSummaries[seat];
            Assert.That(fighter.FighterId, Is.EqualTo(row.FighterId));
            Assert.That(fighter.PlayerIndices, Is.EqualTo(new[] { seat }));
            AssertActual(fighter.Metrics, seat == 0 ? c.PlayerOneStatistics : c.PlayerTwoStatistics);
        }
    }

    [Test]
    public void ParticipantBalance_AllCounterTotalsAndMeansUseAvailableCompletedSamples()
    {
        using var root = new Root();
        var a = Save(root, winner: 0);
        var b = Save(root, winner: 1);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, w =>
            SetStatistics(w.PlayerOneStatistics, 2, 1, 20, 1, 6, 7, 8, 3, 20, 10, 1));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, w =>
            SetStatistics(w.PlayerOneStatistics, 8, 6, 0, 5, 18, 13, 12, 7, 30, 12, 3));
        var m = Analyze(root).Cohorts.Single().ParticipantSummaries[0].Metrics;
        Assert.That(m.StatisticsSampleCount, Is.EqualTo(2));
        Assert.That(m.MissingStatisticsCount, Is.Zero);
        Assert.That(m.TotalFinalDurability, Is.EqualTo(20));
        Assert.That(m.TotalFinalEnergy, Is.EqualTo(6));
        Assert.That(m.AttacksAttempted, Is.EqualTo(10));
        Assert.That(m.AttacksLanded, Is.EqualTo(7));
        Assert.That(m.AttacksMissed, Is.EqualTo(3));
        Assert.That(m.DamageDealt, Is.EqualTo(24));
        Assert.That(m.DamageReceived, Is.EqualTo(20));
        Assert.That(m.EnergyGained, Is.EqualTo(20));
        Assert.That(m.EnergySpent, Is.EqualTo(10));
        Assert.That(m.CardsDrawn, Is.EqualTo(50));
        Assert.That(m.CardsDiscarded, Is.EqualTo(22));
        Assert.That(m.DeckRefreshes, Is.EqualTo(4));
        Assert.That(m.AverageFinalDurability, Is.EqualTo(10d));
        Assert.That(m.AverageFinalEnergy, Is.EqualTo(3d));
        Assert.That(m.AverageAttacksAttempted, Is.EqualTo(5d));
        Assert.That(m.AverageAttacksLanded, Is.EqualTo(3.5d));
        Assert.That(m.AverageAttacksMissed, Is.EqualTo(1.5d));
        Assert.That(m.AverageDamageDealt, Is.EqualTo(12d));
        Assert.That(m.AverageDamageReceived, Is.EqualTo(10d));
        Assert.That(m.AverageEnergyGained, Is.EqualTo(10d));
        Assert.That(m.AverageEnergySpent, Is.EqualTo(5d));
        Assert.That(m.AverageCardsDrawn, Is.EqualTo(25d));
        Assert.That(m.AverageCardsDiscarded, Is.EqualTo(11d));
        Assert.That(m.AverageDeckRefreshes, Is.EqualTo(2d));
        Assert.That(m.ContactRateDenominator, Is.EqualTo(10));
        Assert.That(m.ContactRate.Value, Is.EqualTo(0.7d).Within(1e-12));
        Assert.That(m.MissRate.Value, Is.EqualTo(0.3d).Within(1e-12));
        Assert.That(m.AverageWinnerFinalDurability, Is.EqualTo(20d));
        Assert.That(m.AverageLoserFinalDurability, Is.EqualTo(0d));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ParticipantBalance_OneMissingSeatDoesNotSuppressOtherAvailableSeatOrOutcome(int missing)
    {
        using var root = new Root();
        var c = Save(root, winner: missing);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, w =>
        {
            if (missing == 0) w.PlayerOneStatistics = null;
            else w.PlayerTwoStatistics = null;
            w.FinalizedMatch.RecordAvailability = AnalyticsCompletedRecordAvailability.MissingStatistics.ToString();
            w.FinalizedMatch.RecordSchemaVersion = null;
        });
        var group = Analyze(root).Cohorts.Single();
        Assert.That(group.CompletedWithFullRecordCount, Is.Zero);
        var absent = group.ParticipantSummaries[missing].Metrics;
        var available = group.ParticipantSummaries[1 - missing].Metrics;
        Assert.That(absent.Wins, Is.EqualTo(1));
        Assert.That(absent.WinRate, Is.EqualTo(1d));
        Assert.That(absent.MissingStatisticsCount, Is.EqualTo(1));
        Assert.That(absent.StatisticsSampleCount, Is.Zero);
        Assert.That(absent.AverageFinalDurability, Is.Null);
        Assert.That(absent.AverageWinnerFinalDurability, Is.Null);
        Assert.That(absent.ContactRate, Is.Null);
        Assert.That(available.StatisticsSampleCount, Is.EqualTo(1));
        Assert.That(available.Losses, Is.EqualTo(1));
        Assert.That(available.LoserStatisticsSampleCount, Is.EqualTo(1));
    }

    [Test]
    public void ParticipantBalance_MissingStatisticsDoNotDiluteMeans()
    {
        using var root = new Root();
        var good = Save(root, winner: 0);
        var missing = Save(root, winner: 0);
        Rewrite(root, good, AnalyticsStoredCaptureKind.Completed, w =>
            SetStatistics(w.PlayerOneStatistics, 3, 2, 30, 4, 9, 2, 5, 1, 8, 2, 0));
        Rewrite(root, missing, AnalyticsStoredCaptureKind.Completed, w =>
        {
            w.PlayerOneStatistics = null;
            w.FinalizedMatch.RecordAvailability = AnalyticsCompletedRecordAvailability.MissingStatistics.ToString();
            w.FinalizedMatch.RecordSchemaVersion = null;
        });
        var m = Analyze(root).Cohorts.Single().ParticipantSummaries[0].Metrics;
        Assert.That(m.Wins, Is.EqualTo(2));
        Assert.That(m.WinRateDenominator, Is.EqualTo(2));
        Assert.That(m.StatisticsSampleCount, Is.EqualTo(1));
        Assert.That(m.MissingStatisticsCount, Is.EqualTo(1));
        Assert.That(m.AverageFinalDurability, Is.EqualTo(30d));
        Assert.That(m.AverageDamageDealt, Is.EqualTo(9d));
        Assert.That(m.WinnerStatisticsSampleCount, Is.EqualTo(1));
        Assert.That(m.AverageWinnerFinalDurability, Is.EqualTo(30d));
    }

    [TestCase(AnalyticsStoredCaptureKind.Aborted)]
    [TestCase(AnalyticsStoredCaptureKind.Partial)]
    public void ParticipantBalance_IncompleteCapturedCountersNeverBecomeCompletedStatistics(AnalyticsStoredCaptureKind kind)
    {
        using var root = new Root();
        var c = Save(root, kind);
        Rewrite(root, c, kind, w =>
            SetStatistics(w.PlayerOneStatistics, 10, 8, 25, 3, 12, 13, 9, 5, 40, 20, 4));
        var m = Analyze(root).Cohorts.Single().ParticipantSummaries[0].Metrics;
        Assert.That(m.CaptureAppearances, Is.EqualTo(1));
        Assert.That(m.CompletedAppearances, Is.Zero);
        Assert.That(m.StatisticsSampleCount, Is.Zero);
        Assert.That(m.AttacksAttempted, Is.Zero);
        Assert.That(m.DamageDealt, Is.Zero);
        Assert.That(m.AverageDamageDealt, Is.Null);
        Assert.That(m.ContactRate, Is.Null);
        Assert.That(m.WinRate, Is.Null);
    }

    [Test]
    public void ParticipantBalance_ZeroAttacksIsNotAMeasuredZeroContactRate()
    {
        using var root = new Root();
        var c = Save(root);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, w =>
            SetStatistics(w.PlayerOneStatistics, 0, 0, 20, 0, 0, 0, 0, 0, 0, 0, 0));
        var m = Analyze(root).Cohorts.Single().ParticipantSummaries[0].Metrics;
        Assert.That(m.StatisticsSampleCount, Is.EqualTo(1));
        Assert.That(m.AverageDamageDealt, Is.EqualTo(0d));
        Assert.That(m.AverageAttacksAttempted, Is.EqualTo(0d));
        Assert.That(m.ContactRateDenominator, Is.Zero);
        Assert.That(m.ContactRate, Is.Null);
        Assert.That(m.MissRate, Is.Null);
    }

    [TestCase(0, 0d)]
    [TestCase(5, 1d)]
    public void ParticipantBalance_ObservedAttemptsWithZeroOrFullContactHaveDefinedRates(int landed, double rate)
    {
        using var root = new Root();
        var c = Save(root);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, w =>
            SetStatistics(w.PlayerOneStatistics, 5, landed, 20, 0, 0, 0, 0, 0, 0, 0, 0));
        var m = Analyze(root).Cohorts.Single().ParticipantSummaries[0].Metrics;
        Assert.That(m.ContactRate, Is.EqualTo(rate));
        Assert.That(m.MissRate, Is.EqualTo(1d - rate));
    }

    [Test]
    public void ParticipantBalance_MirrorPoolCountsTwoAppearancesButOneMatch()
    {
        using var root = new Root();
        Save(root, mirror: true, winner: 0);
        Save(root, mirror: true, winner: 1);
        var cohort = Analyze(root).Cohorts.Single();
        var fighter = cohort.FighterSummaries.Single();
        Assert.That(cohort.CompletedCount, Is.EqualTo(2));
        Assert.That(fighter.PlayerIndices, Is.EqualTo(new[] { 0, 1 }));
        Assert.That(fighter.Metrics.CompletedAppearances, Is.EqualTo(4));
        Assert.That(fighter.Metrics.Wins, Is.EqualTo(2));
        Assert.That(fighter.Metrics.Losses, Is.EqualTo(2));
        Assert.That(fighter.Metrics.WinRate, Is.EqualTo(0.5d));
        Assert.That(fighter.Metrics.StatisticsSampleCount, Is.EqualTo(4));
        Assert.That(fighter.Metrics.TotalFinalDurability,
            Is.EqualTo(cohort.ParticipantSummaries.Sum(x => x.Metrics.TotalFinalDurability)));
        Assert.That(fighter.Metrics.CardsDrawn, Is.EqualTo(cohort.ParticipantSummaries.Sum(x => x.Metrics.CardsDrawn)));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ParticipantBalance_MirrorHumanAndAiRolesAreNotPooled(int humanSeat)
    {
        using var root = new Root();
        Save(root, AnalyticsStoredCaptureKind.Aborted, mirror: true, pve: true, humanSeat: humanSeat);
        var cohort = Analyze(root).Cohorts.Single();
        Assert.That(cohort.FighterSummaries.Count, Is.EqualTo(2));
        Assert.That(cohort.FighterSummaries[humanSeat].ControllerType, Is.EqualTo("Human"));
        Assert.That(cohort.FighterSummaries[1 - humanSeat].ControllerType, Is.EqualTo("AI"));
        Assert.That(cohort.FighterSummaries[1 - humanSeat].AIDifficulty, Is.EqualTo("Easy"));
        Assert.That(cohort.FighterSummaries.All(x => x.PlayerIndices.Count == 1), Is.True);
    }

    [Test]
    public void ParticipantBalance_DevelopmentMirrorPoolsOnlyWithinDevelopmentCohort()
    {
        using var root = new Root();
        Save(root, AnalyticsStoredCaptureKind.Aborted, mirror: true);
        Save(root, AnalyticsStoredCaptureKind.Aborted, mirror: true, pve: true, humanSeat: -1);
        var groups = Analyze(root).Cohorts;
        Assert.That(groups.Count, Is.EqualTo(2));
        var ai = groups.Single(x => x.Key.IsAutomatedPlaytest).FighterSummaries.Single();
        Assert.That(ai.ControllerType, Is.EqualTo("AI"));
        Assert.That(ai.AIDifficulty, Is.EqualTo("Easy"));
        Assert.That(ai.Metrics.CaptureAppearances, Is.EqualTo(2));
        Assert.That(groups.Single(x => !x.Key.IsAutomatedPlaytest).FighterSummaries.Single().ControllerType, Is.EqualTo("Human"));
    }

    [Test]
    public void ParticipantBalance_LongTotalsDoNotTruncatePerMatchIntCounters()
    {
        using var root = new Root();
        var a = Save(root);
        var b = Save(root);
        foreach (var c in new[] { a, b })
            Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, w =>
                SetStatistics(w.PlayerOneStatistics, int.MaxValue, int.MaxValue - 1, 20, 1,
                    int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue));
        var m = Analyze(root).Cohorts.Single().ParticipantSummaries[0].Metrics;
        Assert.That(m.AttacksAttempted, Is.EqualTo(2L * int.MaxValue));
        Assert.That(m.AttacksLanded, Is.EqualTo(2L * (int.MaxValue - 1)));
        Assert.That(m.AttacksMissed, Is.EqualTo(2L));
        Assert.That(m.DamageDealt, Is.EqualTo(2L * int.MaxValue));
        Assert.That(m.CardsDrawn, Is.EqualTo(2L * int.MaxValue));
    }

    [Test]
    public void ParticipantBalance_RevisionsAndQueryResultsRemainSeparate()
    {
        using var root = new Root();
        var a = Save(root, version: "game-a");
        var b = Save(root, version: "game-b");
        Save(root, AnalyticsStoredCaptureKind.Aborted, version: "game-a");
        var groups = Analyze(root).Cohorts;
        Assert.That(groups.Count, Is.EqualTo(2));
        Assert.That(groups.Select(x => x.ParticipantSummaries[0].Metrics.StatisticsSampleCount), Is.EqualTo(new long[] {1, 1}));
        var queried = Analyze(root, new AnalyticsRecordQuery(kind: AnalyticsStoredCaptureKind.Completed));
        Assert.That(queried.Cohorts.SelectMany(x => x.MatchIds), Is.EquivalentTo(new[] {a.MatchId, b.MatchId}));
        Assert.That(queried.Cohorts.All(x => x.ParticipantSummaries[0].Metrics.AbortedAppearances == 0), Is.True);
    }

    [Test]
    public void ParticipantBalance_ExcludedRecordsDoNotProduceFighterRows()
    {
        using var root = new Root();
        Save(root, AnalyticsStoredCaptureKind.Aborted, initialize: false);
        Save(root, version: AnalyticsRecorder.UnspecifiedVersion);
        var report = Analyze(root);
        Assert.That(report.Cohorts, Is.Empty);
        Assert.That(report.ExcludedCaptureCount, Is.EqualTo(2));
    }

    [Test]
    public void ParticipantBalance_StrictFailureAndValidOnlyKeepDenominatorsHonest()
    {
        using var root = new Root();
        var good = Save(root);
        var invalid = Save(root);
        File.WriteAllText(RecordPath(root, invalid, AnalyticsStoredCaptureKind.Completed), "{broken");
        var failed = root.Analyzer().Analyze();
        Assert.That(failed.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.InvalidStoredRecords));
        Assert.That(failed.Cohorts, Is.Empty);
        var group = Analyze(root, skipInvalid: true).Cohorts.Single();
        Assert.That(group.MatchIds.Single(), Is.EqualTo(good.MatchId));
        Assert.That(group.ParticipantSummaries[0].Metrics.StatisticsSampleCount, Is.EqualTo(1));
    }

    [Test]
    public void ParticipantBalance_DuplicateMatchCannotDoubleStatistics()
    {
        using var root = new Root();
        var c = Save(root);
        var good = Save(root);
        string path = RecordPath(root, c, AnalyticsStoredCaptureKind.Completed);
        File.Copy(path, Path.Combine(Path.GetDirectoryName(path), c.MatchId.ToString("D") + ".json"));
        var group = Analyze(root, skipInvalid: true).Cohorts.Single();
        Assert.That(group.MatchIds.Single(), Is.EqualTo(good.MatchId));
        AssertActual(group.ParticipantSummaries[0].Metrics, good.PlayerOneStatistics);
    }

    [Test]
    public void ParticipantBalance_ResultsAndSourceRemainImmutableAcrossReads()
    {
        using var root = new Root();
        Save(root);
        var paths = Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories);
        var originals = paths.Select(File.ReadAllBytes).ToArray();
        var first = Analyze(root).Cohorts.Single();
        var second = Analyze(root).Cohorts.Single();
        Assert.That(second.ParticipantSummaries.Select(x => x.Metrics.CardsDrawn),
            Is.EqualTo(first.ParticipantSummaries.Select(x => x.Metrics.CardsDrawn)));
        Assert.That(second.FighterSummaries.Select(x => x.FighterId),
            Is.EqualTo(first.FighterSummaries.Select(x => x.FighterId)));
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)first.ParticipantSummaries).Clear());
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)first.FighterSummaries).Clear());
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)first.FighterSummaries[0].PlayerIndices).Clear());
        Assert.That(Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories), Is.EquivalentTo(paths));
        for (int i = 0; i < paths.Length; i++) Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(originals[i]));
    }
}
