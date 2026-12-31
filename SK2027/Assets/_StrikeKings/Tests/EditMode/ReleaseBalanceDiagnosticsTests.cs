using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;

public sealed class ReleaseBalanceDiagnosticsTests
{
    private const string First = "fighter_abraxas";
    private const string Second = "fighter_bones";
    private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";

    private static AnalyticsBatchCoordinator Coordinator(bool twoFighters = false,
        bool twoDifficulties = false, int maximumTicks = AnalyticsBatchMatchRunner.DefaultMaximumTicks)
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
        Assert.That(content, Is.Not.Null);
        var plan = AnalyticsBatchPlan.Create(twoFighters ? new[] { First, Second } : new[] { First },
            twoDifficulties ? new[] { AIDifficulty.Easy, AIDifficulty.Medium } : new[] { AIDifficulty.Easy },
            1, 2027, "2027-test", "1.1", "1.1.0");
        return ReleaseBatchFactory.CreateCoordinator(content, plan,
            new AnalyticsSettings(collectionEnabled: true), maximumTicks: maximumTicks);
    }

    private static AnalyticsBatchExecutionSnapshot Run(AnalyticsBatchCoordinator coordinator)
    {
        var snapshot = coordinator.LastSnapshot;
        for (int i = 0; i <= snapshot.Plan.MatchCount && !snapshot.IsTerminal; i++)
        {
            snapshot = coordinator.Advance(1);
            for (int retry = 0; retry < 4 && snapshot.Status == AnalyticsBatchExecutionStatus.CleanupPending; retry++)
                snapshot = coordinator.RetryCleanup();
            Assert.That(snapshot.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Paused)
                .Or.EqualTo(AnalyticsBatchExecutionStatus.Completed)
                .Or.EqualTo(AnalyticsBatchExecutionStatus.StoppedOnFailure));
        }
        Assert.That(snapshot.IsTerminal, Is.True);
        return snapshot;
    }

    // The approved fighter IDs and report headers used here contain no
    // delimiters; this reader is intentionally limited to these fixtures.
    private static string[][] Rows(string csv)
        => csv.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Skip(1).Select(line => line.Split(',')).ToArray();

    private static int Integer(string value) => int.Parse(value, CultureInfo.InvariantCulture);

    [Test]
    public void CompletedTwoFighterMatrix_ReportsActualOutcomesByDifficultyAndExcludesMirrors()
    {
        var snapshot = Run(Coordinator(twoFighters: true, twoDifficulties: true));
        Assert.That(snapshot.AllSucceeded, Is.True);
        Assert.That(snapshot.SuccessfulCount, Is.EqualTo(16));
        var report = ReleaseBalanceDiagnostics.Build(snapshot);
        Assert.That(report.BatchId, Is.EqualTo(snapshot.BatchId));
        var profiles = Rows(report.ProfileCsv);
        var fighters = Rows(report.FighterCsv);
        var matchups = Rows(report.MatchupCsv);
        Assert.That(profiles.Length, Is.EqualTo(2));
        Assert.That(fighters.Length, Is.EqualTo(4));
        Assert.That(matchups.Length, Is.EqualTo(2));

        foreach (var difficulty in snapshot.Plan.Difficulties)
        {
            string name = difficulty.ToString();
            var entries = snapshot.Entries.Where(e => e.Match.Difficulty == difficulty).ToArray();
            var nonMirrors = entries.Where(e => e.Match.PlayerOneFighterId != e.Match.PlayerTwoFighterId).ToArray();
            var profile = profiles.Single(r => r[3] == name);
            Assert.That(Integer(profile[4]), Is.EqualTo(8));
            Assert.That(Integer(profile[5]), Is.EqualTo(8));
            Assert.That(Integer(profile[6]), Is.EqualTo(8));
            Assert.That(Integer(profile[7]), Is.Zero);
            Assert.That(Integer(profile[8]), Is.Zero);
            Assert.That(Integer(profile[9]), Is.EqualTo(4));
            Assert.That(Integer(profile[10]), Is.EqualTo(entries.Count(e =>
                e.AcceptedCapture.FinalizedMatch.WinnerPlayerIndex == e.Match.OpeningPlayerIndex)));
            Assert.That(Integer(profile[12]), Is.EqualTo(entries.Count(e =>
                e.AcceptedCapture.FinalizedMatch.WinnerPlayerIndex == 0)));
            Assert.That(double.Parse(profile[14], CultureInfo.InvariantCulture),
                Is.EqualTo(entries.Average(e => e.AcceptedCapture.FinalizedMatch.TotalTurns)).Within(0.000001));

            foreach (var fighter in snapshot.Plan.FighterIds)
            {
                var row = fighters.Single(r => r[2] == name && r[3] == fighter);
                int wins = nonMirrors.Count(e => (e.AcceptedCapture.FinalizedMatch.WinnerPlayerIndex == 0
                    ? e.Match.PlayerOneFighterId : e.Match.PlayerTwoFighterId) == fighter);
                Assert.That(Integer(row[4]), Is.EqualTo(4));
                Assert.That(Integer(row[5]), Is.EqualTo(wins));
                Assert.That(Integer(row[6]), Is.EqualTo(4 - wins));
                Assert.That(Integer(row[8]), Is.EqualTo(2));
                Assert.That(Integer(row[9]), Is.EqualTo(2));
                Assert.That(Integer(row[12]), Is.EqualTo(2));
                Assert.That(Integer(row[10]) + Integer(row[13]), Is.EqualTo(wins));
            }
            var matchup = matchups.Single(r => r[2] == name);
            Assert.That(matchup[3], Is.EqualTo(First));
            Assert.That(matchup[4], Is.EqualTo(Second));
            Assert.That(Integer(matchup[5]), Is.EqualTo(4));
            Assert.That(Integer(matchup[6]) + Integer(matchup[7]), Is.EqualTo(4));
        }

        var repeated = ReleaseBalanceDiagnostics.Build(snapshot);
        Assert.That(repeated.ProfileCsv, Is.EqualTo(report.ProfileCsv));
        Assert.That(repeated.FighterCsv, Is.EqualTo(report.FighterCsv));
        Assert.That(repeated.MatchupCsv, Is.EqualTo(report.MatchupCsv));
    }

    [Test]
    public void MirrorOnlyBatch_HasNoFighterCompetitiveWinRate()
    {
        var snapshot = Run(Coordinator());
        Assert.That(snapshot.AllSucceeded, Is.True);
        var report = ReleaseBalanceDiagnostics.Build(snapshot);
        var profile = Rows(report.ProfileCsv).Single();
        var fighter = Rows(report.FighterCsv).Single();
        Assert.That(Integer(profile[6]), Is.EqualTo(2));
        Assert.That(Integer(profile[9]), Is.EqualTo(2));
        Assert.That(Integer(fighter[4]), Is.Zero);
        Assert.That(fighter[7], Is.Empty);
        Assert.That(Integer(fighter[8]), Is.EqualTo(2));
        Assert.That(fighter[11], Is.Empty);
        Assert.That(fighter[14], Is.Empty);
        Assert.That(Rows(report.MatchupCsv), Is.Empty);
    }

    [Test]
    public void BoundedAbort_IsReportedAsFailedAndHasNoOutcomeMetrics()
    {
        var snapshot = Run(Coordinator(maximumTicks: 1));
        Assert.That(snapshot.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.StoppedOnFailure));
        Assert.That(snapshot.AbortedCaptureCount, Is.EqualTo(1));
        var report = ReleaseBalanceDiagnostics.Build(snapshot);
        var profile = Rows(report.ProfileCsv).Single();
        Assert.That(Integer(profile[4]), Is.EqualTo(2));
        Assert.That(Integer(profile[5]), Is.EqualTo(1));
        Assert.That(Integer(profile[6]), Is.Zero);
        Assert.That(Integer(profile[7]), Is.EqualTo(1));
        Assert.That(Integer(profile[8]), Is.EqualTo(1));
        Assert.That(profile[11], Is.Empty);
        Assert.That(profile[13], Is.Empty);
        Assert.That(profile[14], Is.Empty);
        Assert.That(profile[15], Is.Empty);
    }

    [Test]
    public void CancelledBeforeStart_ReportsPlannedButNoObservedOutcomes()
    {
        var snapshot = Coordinator(twoFighters: true).Advance(1, new CancellationToken(true));
        Assert.That(snapshot.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Cancelled));
        var report = ReleaseBalanceDiagnostics.Build(snapshot);
        var profile = Rows(report.ProfileCsv).Single();
        Assert.That(Integer(profile[4]), Is.EqualTo(8));
        Assert.That(Integer(profile[5]), Is.Zero);
        Assert.That(Integer(profile[8]), Is.EqualTo(8));
        Assert.That(profile[11], Is.Empty);
        var matchup = Rows(report.MatchupCsv).Single();
        Assert.That(Integer(matchup[5]), Is.Zero);
        Assert.That(matchup[8], Is.Empty);
        Assert.That(matchup[9], Is.Empty);
    }

    [Test]
    public void ReadyBatch_CannotBeUsedForTerminalDiagnostics()
    {
        Assert.Throws<InvalidOperationException>(() => ReleaseBalanceDiagnostics.Build(Coordinator().LastSnapshot));
        Assert.Throws<ArgumentNullException>(() => ReleaseBalanceDiagnostics.Build(null));
    }
}
