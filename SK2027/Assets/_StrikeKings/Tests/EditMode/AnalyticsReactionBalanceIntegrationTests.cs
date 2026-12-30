using System;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsReactionBalanceIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class Root : IDisposable
    {
        public string PathName { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-ReactionBalance-" + Guid.NewGuid().ToString("N"));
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

    private static AnalyticsStorageWire.ReactionStats Row(int seat, int claimed = 0, int declined = 0,
        int timedOut = 0, int canceled = 0, int submitted = 0, int resolved = 0) =>
        new AnalyticsStorageWire.ReactionStats
        {
            PlayerIndex = seat, WindowsOffered = claimed + declined + timedOut + canceled,
            WindowsClaimed = claimed, WindowsDeclined = declined, WindowsTimedOut = timedOut,
            WindowsCanceled = canceled, ReactionsSubmitted = submitted, ReactionsResolved = resolved
        };

    private static AnalyticsStorageWire.ReactionObservation Observation(AnalyticsStorageWire.ReactionStats row,
        int pending = 0, int lateDeclined = 0, int lateCanceled = 0, int multiple = 0,
        int extraSubmitted = 0, int extraResolved = 0, int samples = 0, double? mean = null) =>
        new AnalyticsStorageWire.ReactionObservation
        {
            Statistics = row, ObservedWindowsOffered = row.WindowsOffered + pending,
            DeclinedAfterClaim = lateDeclined, CanceledAfterClaim = lateCanceled,
            WindowsWithAdditionalSelections = multiple, AdditionalReactionsSubmitted = extraSubmitted,
            AdditionalReactionsResolved = extraResolved, ClaimDurationSampleCount = samples,
            AverageClaimSeconds = mean
        };

    // Historical fixture: no invented gameplay events or edits outside temp storage.
    private static void Rewrite(Root root, AnalyticsCaptureClosure capture, AnalyticsStoredCaptureKind kind,
        AnalyticsStorageWire.ReactionStats[] primary, params AnalyticsStorageWire.ReactionObservation[] observed)
    {
        var wire = AnalyticsStorageWire.Envelope.From(capture);
        wire.ReactionStatistics = primary;
        wire.ReactionObservations = observed;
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
            Assert.That(cohort.ReactionSummaries.Select(x => x.PlayerIndex), Is.EqualTo(new[] { 0, 1 }));
            foreach (var row in cohort.ReactionSummaries)
            {
                Assert.That(row.StatisticsSampleCount + row.MissingStatisticsCount, Is.EqualTo(cohort.CompletedCount));
                Assert.That(row.ObservationSampleCount + row.MissingObservationCount + row.InconsistentObservationCount,
                    Is.EqualTo(cohort.CompletedCount));
                Assert.That(row.ObservationSampleCount, Is.LessThanOrEqualTo(row.StatisticsSampleCount));
                Assert.That(row.WindowsOffered, Is.EqualTo(row.WindowsClaimed + row.WindowsDeclined +
                    row.WindowsTimedOut + row.WindowsCanceled));
                Assert.That(row.ClaimDurationSampleCount, Is.LessThanOrEqualTo(row.ObservedWindowsClaimed));
                Assert.That(row.SelectionDurationSampleCount, Is.Zero);
                Assert.That(row.AverageSelectionSeconds, Is.Null);
            }
        }
        return result;
    }

    [Test]
    public void ReactionBalance_RealZeroRowsAreAvailableForBothSeats()
    {
        using var root = new Root();
        var c = Save(root);
        var group = Analyze(root).Cohorts.Single();
        foreach (var row in group.ReactionSummaries)
        {
            var p = row.PlayerIndex == 0 ? c.Metadata.PlayerOne : c.Metadata.PlayerTwo;
            Assert.That(row.FighterId, Is.EqualTo(p.FighterId));
            Assert.That(row.ControllerType, Is.EqualTo(p.ControllerType));
            Assert.That(row.AIDifficulty, Is.EqualTo(p.AIDifficulty));
            Assert.That(row.IsOpeningSeat, Is.EqualTo(row.PlayerIndex == c.StartInfo.OpeningPlayerIndex));
            Assert.That(row.StatisticsSampleCount, Is.EqualTo(1));
            Assert.That(row.ObservationSampleCount, Is.EqualTo(1));
            Assert.That(row.WindowsOffered, Is.Zero);
            Assert.That(row.ClaimRate, Is.Null);
            Assert.That(row.AverageClaimsPerMatch, Is.EqualTo(0d));
            Assert.That(row.AverageClaimSeconds, Is.Null);
        }
    }

    [Test]
    public void ReactionBalance_WeightedRatesAndTimingUseIndependentDenominators()
    {
        using var root = new Root();
        var a = Save(root); var b = Save(root); Save(root); // available zero
        var x = Row(0, 1, 1, submitted: 1, resolved: 1);
        var y = Row(0, 3, 2, 2, 1, 3, 2);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, new[] { x }, Observation(x, samples: 1, mean: 0.5d));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, new[] { y },
            Observation(y, pending: 2, lateDeclined: 1, lateCanceled: 1, samples: 3, mean: 2d));
        var row = Analyze(root).Cohorts.Single().ReactionSummaries[0];
        Assert.That(row.StatisticsSampleCount, Is.EqualTo(3));
        Assert.That(row.ObservationSampleCount, Is.EqualTo(3));
        Assert.That(row.MatchesWithClassifiedWindows, Is.EqualTo(2));
        Assert.That(row.MatchesWithClaims, Is.EqualTo(2));
        Assert.That(row.MatchesWithSubmissions, Is.EqualTo(2));
        Assert.That(row.WindowsOffered, Is.EqualTo(10));
        Assert.That(row.WindowsClaimed, Is.EqualTo(4));
        Assert.That(row.WindowsDeclined, Is.EqualTo(3));
        Assert.That(row.WindowsTimedOut, Is.EqualTo(2));
        Assert.That(row.WindowsCanceled, Is.EqualTo(1));
        Assert.That(row.ReactionsSubmitted, Is.EqualTo(4));
        Assert.That(row.ReactionsResolved, Is.EqualTo(3));
        Assert.That(row.ClaimRateDenominator, Is.EqualTo(10));
        Assert.That(row.ResolutionRateDenominator, Is.EqualTo(4));
        Assert.That(row.ClaimRate, Is.EqualTo(0.4d));
        Assert.That(row.DeclineRate, Is.EqualTo(0.3d));
        Assert.That(row.TimeoutRate, Is.EqualTo(0.2d));
        Assert.That(row.CancellationRate, Is.EqualTo(0.1d));
        Assert.That(row.ReactionResolutionRate, Is.EqualTo(0.75d));
        Assert.That(row.ObservedWindowsOffered, Is.EqualTo(12));
        Assert.That(row.ObservedClassifiedWindows, Is.EqualTo(10));
        Assert.That(row.PendingUnclassifiedWindows, Is.EqualTo(2));
        Assert.That(row.ObservedClaimRate.Value, Is.EqualTo(4d / 12).Within(1e-12));
        Assert.That(row.ClassificationRate.Value, Is.EqualTo(10d / 12).Within(1e-12));
        Assert.That(row.PostClaimDeclineRate, Is.EqualTo(0.25d));
        Assert.That(row.PostClaimCancellationRate, Is.EqualTo(0.25d));
        Assert.That(row.AverageClassifiedWindowsPerMatch.Value, Is.EqualTo(10d / 3).Within(1e-12));
        Assert.That(row.AverageClaimsPerMatch.Value, Is.EqualTo(4d / 3).Within(1e-12));
        Assert.That(row.AverageSubmissionsPerMatch.Value, Is.EqualTo(4d / 3).Within(1e-12));
        Assert.That(row.ClaimDurationSampleCount, Is.EqualTo(4));
        Assert.That(row.AverageClaimSeconds, Is.EqualTo(1.625d));
        Assert.That(row.ClaimTimingCoverage, Is.EqualTo(1d));
    }

    [Test]
    public void ReactionBalance_MissingSeatRowIsNotAnObservedZero()
    {
        using var root = new Root();
        var a = Save(root); var b = Save(root); var c = Save(root);
        var x = Row(0, claimed: 3);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, new[] { x }, Observation(x));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, Array.Empty<AnalyticsStorageWire.ReactionStats>());
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, null);
        var group = Analyze(root).Cohorts.Single();
        var first = group.ReactionSummaries[0];
        var second = group.ReactionSummaries[1];
        Assert.That(first.StatisticsSampleCount, Is.EqualTo(1));
        Assert.That(first.MissingStatisticsCount, Is.EqualTo(2));
        Assert.That(first.AverageClaimsPerMatch, Is.EqualTo(3d));
        Assert.That(second.StatisticsSampleCount, Is.Zero);
        Assert.That(second.MissingStatisticsCount, Is.EqualTo(3));
        Assert.That(second.AverageClaimsPerMatch, Is.Null);
        Assert.That(second.ClaimRate, Is.Null);
    }

    [Test]
    public void ReactionBalance_MissingSupplementDoesNotDiluteObservedRates()
    {
        using var root = new Root();
        var a = Save(root); var b = Save(root);
        var x = Row(0, claimed: 2, submitted: 1, resolved: 1);
        var y = Row(0, claimed: 8, submitted: 5, resolved: 4);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, new[] { x },
            Observation(x, lateCanceled: 1, samples: 1, mean: 1.5d));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, new[] { y },
            (AnalyticsStorageWire.ReactionObservation[])null);
        var row = Analyze(root).Cohorts.Single().ReactionSummaries[0];
        Assert.That(row.StatisticsSampleCount, Is.EqualTo(2));
        Assert.That(row.ObservationSampleCount, Is.EqualTo(1));
        Assert.That(row.MissingObservationCount, Is.EqualTo(1));
        Assert.That(row.WindowsClaimed, Is.EqualTo(10));
        Assert.That(row.ObservedWindowsClaimed, Is.EqualTo(2));
        Assert.That(row.ObservedReactionsSubmitted, Is.EqualTo(1));
        Assert.That(row.ObservedReactionsResolved, Is.EqualTo(1));
        Assert.That(row.PostClaimCancellationRate, Is.EqualTo(0.5d));
        Assert.That(row.ClaimTimingCoverage, Is.EqualTo(0.5d));
        Assert.That(row.AverageClaimSeconds, Is.EqualTo(1.5d));
    }

    [Test]
    public void ReactionBalance_PendingOfferIsNotDeclinedOrTimedOut()
    {
        using var root = new Root();
        var c = Save(root);
        var row = Row(1);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { row }, Observation(row, pending: 2));
        var result = Analyze(root).Cohorts.Single().ReactionSummaries[1];
        Assert.That(result.WindowsOffered, Is.Zero);
        Assert.That(result.WindowsTimedOut, Is.Zero);
        Assert.That(result.WindowsDeclined, Is.Zero);
        Assert.That(result.ClaimRate, Is.Null);
        Assert.That(result.ObservedClaimRate, Is.EqualTo(0d));
        Assert.That(result.PendingUnclassifiedWindows, Is.EqualTo(2));
        Assert.That(result.ClassificationRate, Is.EqualTo(0d));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionBalance_ZeroTimeIsMeasuredButMissingTimeIsNot(bool measured)
    {
        using var root = new Root();
        var c = Save(root);
        var row = Row(0, claimed: 1);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { row }, Observation(row,
            samples: measured ? 1 : 0, mean: measured ? (double?)0d : null));
        var report = Analyze(root).Cohorts.Single().ReactionSummaries[0];
        Assert.That(report.ClaimDurationSampleCount, Is.EqualTo(measured ? 1 : 0));
        Assert.That(report.AverageClaimSeconds, Is.EqualTo(measured ? (double?)0d : null));
        Assert.That(report.ClaimTimingCoverage, Is.EqualTo(measured ? 1d : 0d));
    }

    [Test]
    public void ReactionBalance_AdditionalSelectionsRemainUnderOneClaim()
    {
        using var root = new Root();
        var c = Save(root);
        var row = Row(0, claimed: 1, submitted: 2, resolved: 2);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { row },
            Observation(row, multiple: 1, extraSubmitted: 1, extraResolved: 1, samples: 1, mean: 1d));
        var summary = Analyze(root).Cohorts.Single().ReactionSummaries[0];
        Assert.That(summary.WindowsClaimed, Is.EqualTo(1));
        Assert.That(summary.ClaimRate, Is.EqualTo(1d));
        Assert.That(summary.ReactionsSubmittedPerClaim, Is.EqualTo(2d));
        Assert.That(summary.ReactionResolutionRate, Is.EqualTo(1d));
        Assert.That(summary.WindowsWithAdditionalSelections, Is.EqualTo(1));
        Assert.That(summary.AdditionalReactionsSubmitted, Is.EqualTo(1));
        Assert.That(summary.AdditionalReactionsResolved, Is.EqualTo(1));
        Assert.That(summary.AdditionalSelectionWindowRate, Is.EqualTo(1d));
        Assert.That(summary.AdditionalReactionResolutionRate, Is.EqualTo(1d));
    }

    [TestCase("duplicate")]
    [TestCase("mismatch")]
    [TestCase("timing")]
    [TestCase("late")]
    [TestCase("additional")]
    [TestCase("first-selection")]
    public void ReactionBalance_InconsistentSupplementExcludedWithoutDamagingPrimaryOrOtherSeat(string problem)
    {
        using var root = new Root();
        var c = Save(root);
        var a = Row(0, claimed: 2, submitted: 2, resolved: 1);
        var b = Row(1, declined: 1);
        var obs = Observation(a, samples: 1, mean: 1d);
        var other = Observation(b);
        AnalyticsStorageWire.ReactionObservation[] rows = { obs, other };
        switch (problem)
        {
            case "duplicate": rows = new[] { obs, obs, other }; break;
            case "mismatch": obs.Statistics = Row(0, claimed: 1); break;
            case "timing": obs.ClaimDurationSampleCount = 3; break;
            case "late": obs.DeclinedAfterClaim = 2; obs.CanceledAfterClaim = 1; break;
            case "additional": obs.AdditionalReactionsSubmitted = 1; obs.AdditionalReactionsResolved = 2; break;
            case "first-selection":
                obs.WindowsWithAdditionalSelections = 1;
                obs.AdditionalReactionsSubmitted = 1;
                obs.AdditionalReactionsResolved = 1; // no resolved first selection
                break;
        }
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { a, b }, rows);
        var group = Analyze(root).Cohorts.Single();
        var first = group.ReactionSummaries[0]; var second = group.ReactionSummaries[1];
        Assert.That(first.StatisticsSampleCount, Is.EqualTo(1));
        Assert.That(first.WindowsClaimed, Is.EqualTo(2));
        Assert.That(first.ReactionsResolved, Is.EqualTo(1));
        Assert.That(first.ObservationSampleCount, Is.Zero);
        Assert.That(first.InconsistentObservationCount, Is.EqualTo(1));
        Assert.That(first.AverageClaimSeconds, Is.Null);
        Assert.That(first.MissingObservationCount, Is.Zero);
        Assert.That(second.ObservationSampleCount, Is.EqualTo(1));
        Assert.That(second.WindowsDeclined, Is.EqualTo(1));
    }

    [TestCase(AnalyticsStoredCaptureKind.Aborted)]
    [TestCase(AnalyticsStoredCaptureKind.Partial)]
    public void ReactionBalance_IncompleteCapturesDoNotContribute(AnalyticsStoredCaptureKind kind)
    {
        using var root = new Root();
        var a = Save(root);
        var b = Save(root, kind);
        var first = Row(0, claimed: 1);
        var second = Row(0, claimed: 5);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, new[] { first }, Observation(first, samples: 1, mean: 1d));
        Rewrite(root, b, kind, new[] { second }, Observation(second, samples: 5, mean: 2d));
        var row = Analyze(root).Cohorts.Single().ReactionSummaries[0];
        Assert.That(row.WindowsClaimed, Is.EqualTo(1));
        Assert.That(row.ClaimDurationSampleCount, Is.EqualTo(1));
        Assert.That(row.AverageClaimSeconds, Is.EqualTo(1d));
    }

    [Test]
    public void ReactionBalance_LargeCountersAndWeightedMeanStayFinite()
    {
        using var root = new Root();
        foreach (var c in new[] { Save(root), Save(root) })
        {
            var x = Row(0, claimed: int.MaxValue);
            Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { x },
                Observation(x, samples: int.MaxValue, mean: 1.5d));
        }
        var row = Analyze(root).Cohorts.Single().ReactionSummaries[0];
        Assert.That(row.WindowsClaimed, Is.EqualTo(2L * int.MaxValue));
        Assert.That(row.ClaimDurationSampleCount, Is.EqualTo(2L * int.MaxValue));
        Assert.That(row.AverageClaimSeconds, Is.EqualTo(1.5d));
        Assert.That(row.ClaimTimingCoverage, Is.EqualTo(1d));
    }

    [Test]
    public void ReactionBalance_MirrorSeatsRemainSeparate()
    {
        using var root = new Root();
        var c = Save(root, mirror: true);
        var a = Row(0, claimed: 1);
        var b = Row(1, timedOut: 2);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { a, b }, Observation(a), Observation(b));
        var rows = Analyze(root).Cohorts.Single().ReactionSummaries;
        Assert.That(rows[0].FighterId, Is.EqualTo(rows[1].FighterId));
        Assert.That(rows[0].ClaimRate, Is.EqualTo(1d));
        Assert.That(rows[1].TimeoutRate, Is.EqualTo(1d));
        Assert.That(rows[1].WindowsClaimed, Is.Zero);
    }

    [Test]
    public void ReactionBalance_RevisionAndQueryBoundariesNeverPool()
    {
        using var root = new Root();
        var a = Save(root, version: "a");
        var b = Save(root, version: "b");
        Save(root, AnalyticsStoredCaptureKind.Aborted, version: "c");
        var x = Row(0, claimed: 1); var y = Row(0, claimed: 2);
        Rewrite(root, a, AnalyticsStoredCaptureKind.Completed, new[] { x }, Observation(x));
        Rewrite(root, b, AnalyticsStoredCaptureKind.Completed, new[] { y }, Observation(y));
        var groups = Analyze(root, new AnalyticsRecordQuery(kind: AnalyticsStoredCaptureKind.Completed)).Cohorts;
        Assert.That(groups.Count, Is.EqualTo(2));
        Assert.That(groups.Select(g => g.ReactionSummaries[0].WindowsClaimed), Is.EqualTo(new long[] { 1, 2 }));
    }

    [Test]
    public void ReactionBalance_DuplicateAndCorruptRecordsDoNotInflateCounts()
    {
        using var root = new Root();
        var good = Save(root); var duplicate = Save(root); var corrupt = Save(root);
        var x = Row(0, claimed: 1);
        Rewrite(root, good, AnalyticsStoredCaptureKind.Completed, new[] { x }, Observation(x));
        Rewrite(root, duplicate, AnalyticsStoredCaptureKind.Completed, new[] { x }, Observation(x));
        string path = PathFor(root, duplicate, AnalyticsStoredCaptureKind.Completed);
        File.Copy(path, Path.Combine(Path.GetDirectoryName(path), duplicate.MatchId.ToString("D") + ".json"));
        File.WriteAllText(PathFor(root, corrupt, AnalyticsStoredCaptureKind.Completed), "{bad");
        Assert.That(root.Analyzer().Analyze().Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.InvalidStoredRecords));
        var result = Analyze(root, skipInvalid: true);
        Assert.That(result.SkippedInvalidRecords, Is.True);
        Assert.That(result.Cohorts.Single().ReactionSummaries[0].WindowsClaimed, Is.EqualTo(1));
    }

    [Test]
    public void ReactionBalance_DisabledOrExcludedEvidenceIsNotExposed()
    {
        using var root = new Root();
        Save(root, version: AnalyticsRecorder.UnspecifiedVersion);
        Assert.That(Analyze(root).Cohorts, Is.Empty);
        var result = root.Analyzer(false).Analyze();
        Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Disabled));
        Assert.That(result.Cohorts, Is.Empty);
    }

    [Test]
    public void ReactionBalance_ReadOnlyImmutableAndCultureIndependent()
    {
        using var root = new Root();
        var c = Save(root);
        var x = Row(0, claimed: 1);
        Rewrite(root, c, AnalyticsStoredCaptureKind.Completed, new[] { x }, Observation(x, samples: 1, mean: 0.75d));
        var paths = Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories);
        var data = paths.Select(File.ReadAllBytes).ToArray();
        var first = Analyze(root).Cohorts.Single();
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            var second = Analyze(root).Cohorts.Single();
            Assert.That(second.ReactionSummaries[0].AverageClaimSeconds, Is.EqualTo(0.75d));
        }
        finally { CultureInfo.CurrentCulture = prior; }
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)first.ReactionSummaries).Clear());
        Assert.That(Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories), Is.EquivalentTo(paths));
        for (int i = 0; i < paths.Length; i++) Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(data[i]));
    }
}
