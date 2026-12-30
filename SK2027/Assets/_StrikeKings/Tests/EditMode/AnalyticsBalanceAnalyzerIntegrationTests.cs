using System;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsBalanceAnalyzerIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class Root : IDisposable
    {
        public string PathName { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-Balance-" + Guid.NewGuid().ToString("N"));
        public AnalyticsLocalStorage Writer => new AnalyticsLocalStorage(PathName, CapturePolicy());
        public AnalyticsBalanceAnalyzer Analyzer(bool enabled = true) =>
            new AnalyticsBalanceAnalyzer(new AnalyticsLocalStorage(PathName,
                new AnalyticsSettings(localExportEnabled: enabled)));
        public void Dispose()
        {
            if (Directory.Exists(PathName)) Directory.Delete(PathName, true);
            else if (File.Exists(PathName)) File.Delete(PathName);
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

    private AnalyticsCaptureClosure Save(Root root,
        AnalyticsStoredCaptureKind kind = AnalyticsStoredCaptureKind.Completed,
        int winner = 0, string first = "Abraxas", string second = "Bones",
        int seed = 123, string game = "game-1", string rules = "rules-1",
        bool initialize = true, bool pve = false, int humanSeat = 0,
        AIDifficulty difficulty = AIDifficulty.Easy)
    {
        using var catalog = new EffectCatalogTestFixture();
        var settings = CreateSettings(first, second,
            pve ? MatchMode.PlayerVsAI : MatchMode.LocalPlayerVsPlayer, seed);
        using var c = pve ? MatchController.CreateReactionAware(new MatchSettings(settings.Mode,
            MatchInputScheme.KeyboardMouse, difficulty, settings.Seed, settings.CardDatabase,
            settings.PlayerOneFighter, settings.PlayerTwoFighter, settings.ReactionClaimDurationSeconds,
            catalog.Catalog)) : MatchController.Create(settings);
        using var r = new AnalyticsRecorder(CapturePolicy(), game, rules);
        Assert.That(r.TryAttach(c), Is.True);
        if (initialize)
        {
            Assert.That(c.InitializeMatch().Success, Is.True);
            if (pve && humanSeat != -2)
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
        Assert.That(r.CaptureClosure, Is.Not.Null);
        Assert.That(root.Writer.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
        return r.CaptureClosure;
    }

    private static AnalyticsBalanceAnalysisResult Successful(Root root, AnalyticsRecordQuery query = null)
    {
        var report = root.Analyzer().Analyze(query);
        Assert.That(report.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
        Assert.That(report.AnalysisVersion, Is.EqualTo(2));
        Assert.That(report.GroupedCaptureCount + report.ExcludedCaptureCount, Is.EqualTo(report.MatchedRecordCount));
        Assert.That(report.CompletedCaptureCount + report.AbortedCaptureCount + report.PartialCaptureCount,
            Is.EqualTo(report.MatchedRecordCount));
        foreach (var cohort in report.Cohorts)
        {
            Assert.That(cohort.MatchIds.Count, Is.EqualTo(cohort.CaptureCount));
            Assert.That(cohort.WinRateDenominator, Is.EqualTo(cohort.CompletedCount));
            Assert.That(cohort.CompletedWithFullRecordCount + cohort.CompletedWithoutFullRecordCount,
                Is.EqualTo(cohort.CompletedCount));
            Assert.That(cohort.OpeningSeatWins + cohort.NonOpeningSeatWins, Is.EqualTo(cohort.WinRateDenominator));
        }
        return report;
    }

    [Test]
    public void BalanceFoundation_DisabledDoesNotReadOrCreateStorage()
    {
        using var root = new Root();
        File.WriteAllText(root.PathName, "not a directory");
        var report = root.Analyzer(false).Analyze();
        Assert.That(report.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Disabled));
        Assert.That(report.Cohorts, Is.Empty);
        Assert.That(report.Issues, Is.Empty);
        Assert.That(File.ReadAllText(root.PathName), Is.EqualTo("not a directory"));
    }

    [Test]
    public void BalanceFoundation_EmptyStorageIsAValidEmptyReport()
    {
        using var root = new Root();
        var report = Successful(root);
        Assert.That(report.MatchedRecordCount, Is.Zero);
        Assert.That(report.Cohorts, Is.Empty);
        Assert.That(report.ExcludedCaptures, Is.Empty);
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void BalanceFoundation_ActualWinnerAndOpeningSeatAreDistinct(int winner)
    {
        using var root = new Root();
        var capture = Save(root, winner: winner);
        var group = Successful(root).Cohorts.Single();
        Assert.That(group.Key.OpeningPlayerIndex, Is.EqualTo(capture.StartInfo.OpeningPlayerIndex));
        Assert.That(group.Key.PlayerOneFighterId, Is.EqualTo("fighter_abraxas"));
        Assert.That(group.Key.PlayerTwoFighterId, Is.EqualTo("fighter_bones"));
        Assert.That(group.PlayerOneWins, Is.EqualTo(winner == 0 ? 1 : 0));
        Assert.That(group.PlayerTwoWins, Is.EqualTo(winner == 1 ? 1 : 0));
        Assert.That(group.OpeningSeatWins, Is.EqualTo(winner == capture.StartInfo.OpeningPlayerIndex ? 1 : 0));
        Assert.That(group.WinRateDenominator, Is.EqualTo(1));
        Assert.That(group.PlayerOneWinRate, Is.EqualTo(winner == 0 ? 1d : 0d));
        Assert.That(group.CompletedWithFullRecordCount, Is.EqualTo(1));
    }

    [Test]
    public void BalanceFoundation_AbortedAndPartialCapturesDoNotDiluteWinRates()
    {
        using var root = new Root();
        Save(root, winner: 0);
        Save(root, winner: 0);
        Save(root, winner: 1);
        Save(root, AnalyticsStoredCaptureKind.Aborted);
        Save(root, AnalyticsStoredCaptureKind.Partial);
        var report = Successful(root);
        var group = report.Cohorts.Single();
        Assert.That(group.CaptureCount, Is.EqualTo(5));
        Assert.That(group.CompletedCount, Is.EqualTo(3));
        Assert.That(group.AbortedCount, Is.EqualTo(1));
        Assert.That(group.PartialCount, Is.EqualTo(1));
        Assert.That(group.WinRateDenominator, Is.EqualTo(3));
        Assert.That(group.PlayerOneWinRate.Value, Is.EqualTo(2d / 3d).Within(1e-12));
        Assert.That(group.PlayerTwoWinRate.Value, Is.EqualTo(1d / 3d).Within(1e-12));
    }

    [TestCase(AnalyticsStoredCaptureKind.Aborted)]
    [TestCase(AnalyticsStoredCaptureKind.Partial)]
    public void BalanceFoundation_ZeroCompletedSamplesAreNotZeroPercentWins(AnalyticsStoredCaptureKind kind)
    {
        using var root = new Root();
        Save(root, kind);
        var group = Successful(root).Cohorts.Single();
        Assert.That(group.WinRateDenominator, Is.Zero);
        Assert.That(group.PlayerOneWinRate, Is.Null);
        Assert.That(group.PlayerTwoWinRate, Is.Null);
        Assert.That(group.OpeningSeatWinRate, Is.Null);
    }

    [Test]
    public void BalanceFoundation_SeparatesGameAndRulesRevisionsOrdinally()
    {
        using var root = new Root();
        Save(root, game: "game-a");
        Save(root, game: "game-A");
        Save(root, game: "game-a", rules: "rules-2");
        Save(root, game: "game-a");
        var groups = Successful(root).Cohorts;
        Assert.That(groups.Count, Is.EqualTo(3));
        Assert.That(groups.Select(x => x.Key.GameVersion), Is.EqualTo(new[] { "game-A", "game-a", "game-a" }));
        Assert.That(groups.Select(x => x.CaptureCount), Is.EqualTo(new[] { 1, 2, 1 }));
    }

    [Test]
    public void BalanceFoundation_SeparatesOrderedFighterMatchupsAndMirrors()
    {
        using var root = new Root();
        Save(root);
        Save(root, first: "Bones", second: "Abraxas");
        Save(root, second: "Abraxas");
        var groups = Successful(root).Cohorts;
        Assert.That(groups.Count, Is.EqualTo(3));
        Assert.That(groups.Count(x => x.Key.PlayerOneFighterId == x.Key.PlayerTwoFighterId), Is.EqualTo(1));
        Assert.That(groups.All(x => x.WinRateDenominator == 1), Is.True);
    }

    [Test]
    public void BalanceFoundation_SeparatesOpeningSeatsButNotSeedsAlone()
    {
        using var root = new Root();
        int firstSeed = Enumerable.Range(0, 1000).First(x => new Random(x).Next(0, 2) == 0);
        int nextSame = Enumerable.Range(firstSeed + 1, 1000).First(x => new Random(x).Next(0, 2) == 0);
        int other = Enumerable.Range(0, 1000).First(x => new Random(x).Next(0, 2) == 1);
        Save(root, seed: firstSeed);
        Save(root, seed: nextSame);
        Save(root, seed: other);
        var groups = Successful(root).Cohorts;
        Assert.That(groups.Select(x => x.Key.OpeningPlayerIndex), Is.EqualTo(new[] { 0, 1 }));
        Assert.That(groups.Select(x => x.CaptureCount), Is.EqualTo(new[] { 2, 1 }));
    }

    [Test]
    public void BalanceFoundation_SeparatesHumanAndDevelopmentModesAndHumanSeat()
    {
        using var root = new Root();
        Save(root, AnalyticsStoredCaptureKind.Aborted);
        Save(root, AnalyticsStoredCaptureKind.Aborted, pve: true, humanSeat: 0);
        Save(root, AnalyticsStoredCaptureKind.Aborted, pve: true, humanSeat: 1);
        Save(root, AnalyticsStoredCaptureKind.Aborted, pve: true, humanSeat: -1);
        var groups = Successful(root).Cohorts;
        Assert.That(groups.Count, Is.EqualTo(4));
        Assert.That(groups.Count(x => x.Key.MatchMode == MatchMode.LocalPlayerVsPlayer.ToString()), Is.EqualTo(1));
        var batch = groups.Single(x => x.Key.IsAutomatedPlaytest);
        Assert.That(batch.Key.PlayerOneControllerType, Is.EqualTo("AI"));
        Assert.That(batch.Key.PlayerTwoControllerType, Is.EqualTo("AI"));
        var human = groups.Where(x => x.Key.MatchMode == MatchMode.PlayerVsAI.ToString() && !x.Key.IsAutomatedPlaytest).ToArray();
        Assert.That(human.Select(x => x.Key.PlayerOneControllerType), Is.EquivalentTo(new[] { "AI", "Human" }));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(-1)]
    public void BalanceFoundation_DifficultyIsPreservedPerActualAiSeat(int humanSeat)
    {
        using var root = new Root();
        foreach (var difficulty in new[] { AIDifficulty.Easy, AIDifficulty.Medium, AIDifficulty.Hard })
            Save(root, AnalyticsStoredCaptureKind.Aborted, pve: true, humanSeat: humanSeat, difficulty: difficulty);
        var groups = Successful(root).Cohorts;
        Assert.That(groups.Count, Is.EqualTo(3));
        var expected = new[] { "Easy", "Medium", "Hard" };
        Assert.That(groups.Select(x => x.Key.PlayerOneAIDifficulty), Is.EquivalentTo(humanSeat == 0 ? new[] { "", "", "" } : expected));
        Assert.That(groups.Select(x => x.Key.PlayerTwoAIDifficulty), Is.EquivalentTo(humanSeat == 1 ? new[] { "", "", "" } : expected));
    }

    [TestCase(AnalyticsStoredCaptureKind.Aborted)]
    [TestCase(AnalyticsStoredCaptureKind.Partial)]
    public void BalanceFoundation_NoStartupEvidenceIsCountedOnlyAsExcluded(AnalyticsStoredCaptureKind kind)
    {
        using var root = new Root();
        var capture = Save(root, kind, initialize: false);
        var report = Successful(root);
        Assert.That(report.Cohorts, Is.Empty);
        Assert.That(report.ExcludedCaptureCount, Is.EqualTo(1));
        var excluded = report.ExcludedCaptures.Single();
        Assert.That(excluded.MatchId, Is.EqualTo(capture.MatchId));
        Assert.That(excluded.Kind, Is.EqualTo(kind));
        Assert.That(excluded.Reason, Is.EqualTo(AnalyticsBalanceExclusionReason.MissingStartup));
    }

    [Test]
    public void BalanceFoundation_UnenrolledPveDoesNotInventHumanOrAiSeats()
    {
        using var root = new Root();
        var capture = Save(root, AnalyticsStoredCaptureKind.Aborted, pve: true, humanSeat: -2);
        var report = Successful(root);
        Assert.That(report.Cohorts, Is.Empty);
        Assert.That(report.ExcludedCaptures.Single().MatchId, Is.EqualTo(capture.MatchId));
        Assert.That(report.ExcludedCaptures.Single().Reason, Is.EqualTo(AnalyticsBalanceExclusionReason.MissingParticipantMetadata));
    }

    [TestCase("Unspecified", "rules-1")]
    [TestCase("game-1", "Unspecified")]
    [TestCase("unspecified", "rules-1")]
    public void BalanceFoundation_UnspecifiedRevisionCannotBeTreatedAsComparable(string game, string rules)
    {
        using var root = new Root();
        Save(root, AnalyticsStoredCaptureKind.Aborted, game: game, rules: rules);
        var report = Successful(root);
        Assert.That(report.Cohorts, Is.Empty);
        Assert.That(report.ExcludedCaptures.Single().Reason, Is.EqualTo(AnalyticsBalanceExclusionReason.UnspecifiedVersion));
    }

    [Test]
    public void BalanceFoundation_ValidatedTerminalWinnerCountsWithoutFullStatisticsRecord()
    {
        using var root = new Root();
        var original = Save(root, winner: 1);
        // Simulate a valid historical completed capture whose terminal
        // evidence survived but whose full participant statistics did not.
        // Change only the temporary test fixture, never a live match.
        var wire = AnalyticsStorageWire.Envelope.From(original);
        wire.PlayerOneStatistics = null;
        wire.FinalizedMatch.RecordAvailability = AnalyticsCompletedRecordAvailability.MissingStatistics.ToString();
        wire.FinalizedMatch.RecordSchemaVersion = null;
        var incomplete = wire.ToCapture();
        Assert.That(AnalyticsStorageCodec.TrySerialize(CapturePolicy(), incomplete, out string json), Is.True);
        File.WriteAllText(Path.Combine(root.PathName, AnalyticsLocalStorage.CompletedDirectory,
            original.MatchId.ToString("N") + ".json"), json);
        var cohort = Successful(root).Cohorts.Single();
        Assert.That(cohort.CompletedCount, Is.EqualTo(1));
        Assert.That(cohort.CompletedWithFullRecordCount, Is.Zero);
        Assert.That(cohort.CompletedWithoutFullRecordCount, Is.EqualTo(1));
        Assert.That(cohort.PlayerTwoWins, Is.EqualTo(1));
        Assert.That(cohort.WinRateDenominator, Is.EqualTo(1));
    }

    [Test]
    public void BalanceFoundation_ProcessingFaultPrefixIsNotAResult()
    {
        using var root = new Root();
        var original = Save(root, AnalyticsStoredCaptureKind.Partial);
        var wire = AnalyticsStorageWire.Envelope.From(original);
        wire.HasProcessingFault = true;
        wire.LastFullyProcessedSequence = Math.Max(0, wire.LastSequenceNumber - 1);
        wire.Reason = AnalyticsCaptureCloseReason.ProcessingFault.ToString();
        Assert.That(AnalyticsStorageCodec.TrySerialize(CapturePolicy(), wire.ToCapture(), out string json), Is.True);
        File.WriteAllText(Path.Combine(root.PathName, AnalyticsLocalStorage.PartialDirectory,
            original.MatchId.ToString("N") + ".json"), json);
        var cohort = Successful(root).Cohorts.Single();
        Assert.That(cohort.PartialCount, Is.EqualTo(1));
        Assert.That(cohort.ProcessingFaultCount, Is.EqualTo(1));
        Assert.That(cohort.WinRateDenominator, Is.Zero);
        Assert.That(cohort.PlayerOneWinRate, Is.Null);
    }

    [Test]
    public void BalanceFoundation_QueryIsAppliedBeforeCohortAccounting()
    {
        using var root = new Root();
        var wanted = Save(root);
        Save(root, AnalyticsStoredCaptureKind.Aborted);
        Save(root, first: "Cyrus", second: "Titan");
        var report = Successful(root, new AnalyticsRecordQuery(kind: AnalyticsStoredCaptureKind.Completed,
            fighterId: "fighter_abraxas"));
        Assert.That(report.CandidateFileCount, Is.EqualTo(3));
        Assert.That(report.ValidRecordCount, Is.EqualTo(3));
        Assert.That(report.MatchedRecordCount, Is.EqualTo(1));
        Assert.That(report.Cohorts.Single().MatchIds.Single(), Is.EqualTo(wanted.MatchId));
    }

    [Test]
    public void BalanceFoundation_StrictInvalidRecordRejectionAndExplicitValidOnly()
    {
        using var root = new Root();
        var good = Save(root);
        var bad = Save(root, AnalyticsStoredCaptureKind.Aborted);
        string path = Path.Combine(root.PathName, AnalyticsLocalStorage.AbortedDirectory, bad.MatchId.ToString("N") + ".json");
        File.WriteAllText(path, "{bad");
        var query = new AnalyticsRecordQuery(kind: AnalyticsStoredCaptureKind.Completed);
        var strict = root.Analyzer().Analyze(query);
        Assert.That(strict.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.InvalidStoredRecords));
        Assert.That(strict.Cohorts, Is.Empty);
        Assert.That(strict.CompletedCaptureCount, Is.Zero);
        Assert.That(strict.Issues.Single().MatchId, Is.EqualTo(bad.MatchId));
        var allowed = root.Analyzer().Analyze(query, skipInvalidRecords: true);
        Assert.That(allowed.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
        Assert.That(allowed.SkippedInvalidRecords, Is.True);
        Assert.That(allowed.Cohorts.Single().MatchIds.Single(), Is.EqualTo(good.MatchId));
        Assert.That(allowed.Issues.Count, Is.EqualTo(1));
        Assert.That(File.ReadAllText(path), Is.EqualTo("{bad"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BalanceFoundation_IncompleteDiscoveryNeverReturnsComputedCohorts(bool skip)
    {
        using var root = new Root();
        File.WriteAllText(root.PathName, "not a directory");
        var result = root.Analyzer().Analyze(skipInvalidRecords: skip);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.DiscoveryIncomplete));
        Assert.That(result.Cohorts, Is.Empty);
        Assert.That(result.GroupedCaptureCount, Is.Zero);
        Assert.That(result.Issues.Single().Kind, Is.EqualTo(AnalyticsDiscoveryIssueKind.StorageUnavailable));
    }

    [Test]
    public void BalanceFoundation_DuplicateMatchIdentityCannotIncreaseDenominator()
    {
        using var root = new Root();
        var duplicate = Save(root);
        var good = Save(root);
        string folder = Path.Combine(root.PathName, AnalyticsLocalStorage.CompletedDirectory);
        File.Copy(Path.Combine(folder, duplicate.MatchId.ToString("N") + ".json"),
            Path.Combine(folder, duplicate.MatchId.ToString("D") + ".json"));
        var report = root.Analyzer().Analyze(skipInvalidRecords: true);
        Assert.That(report.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
        Assert.That(report.Cohorts.Single().WinRateDenominator, Is.EqualTo(1));
        Assert.That(report.Cohorts.Single().MatchIds.Single(), Is.EqualTo(good.MatchId));
        Assert.That(report.Issues.Any(x => x.Kind == AnalyticsDiscoveryIssueKind.IdentityConflict), Is.True);
    }

    [Test]
    public void BalanceFoundation_ReportsAreReadOnlyAndDeterministicAcrossCultures()
    {
        using var root = new Root();
        Save(root, game: "z");
        Save(root, game: "a");
        Save(root, game: "a");
        var paths = Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories);
        var bytes = paths.Select(File.ReadAllBytes).ToArray();
        var first = Successful(root);
        var priorCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            var second = Successful(root);
            Assert.That(second.Cohorts.Select(x => x.Key), Is.EqualTo(first.Cohorts.Select(x => x.Key)));
            Assert.That(second.Cohorts.SelectMany(x => x.MatchIds), Is.EqualTo(first.Cohorts.SelectMany(x => x.MatchIds)));
            Assert.That(second.Cohorts.Select(x => x.Key.GetHashCode()), Is.EqualTo(first.Cohorts.Select(x => x.Key.GetHashCode())));
        }
        finally { CultureInfo.CurrentCulture = priorCulture; }
        Assert.That(Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories), Is.EquivalentTo(paths));
        for (int i = 0; i < paths.Length; i++) Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(bytes[i]));
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)first.Cohorts).Clear());
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)first.Cohorts[0].MatchIds).Clear());
    }

    [Test]
    public void BalanceFoundation_ObserverCannotRunAnalysisDuringGameplayPublication()
    {
        using var root = new Root();
        var analyzer = root.Analyzer();
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        AnalyticsBalanceAnalysisResult during = null;
        var callback = new Callback(e =>
        {
            if (e.EventType == GameplayEventType.MatchStarted) during = analyzer.Analyze();
        });
        Assert.That(c.RegisterGameplayObserver(callback), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(during, Is.Not.Null);
        Assert.That(during.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.DeferredDuringGameplayPublication));
        Assert.That(Directory.Exists(root.PathName), Is.False);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(analyzer.Analyze().Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
    }
}
