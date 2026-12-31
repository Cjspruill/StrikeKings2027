using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;

public sealed class ReleaseBatchStressTests
{
    private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";
    private const int BaseSeed = 2027;

    private static ReleaseMatchContent Content()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
        Assert.That(content, Is.Not.Null);
        return content;
    }

    private static AnalyticsSettings Policy()
        => new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true,
            localExportEnabled: true);

    private sealed class TemporaryArchive : IDisposable
    {
        internal string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "SK-Release-Stress-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, true);
        }
    }

    private static string Diagnostics(AnalyticsBatchExecutionSnapshot snapshot)
    {
        var failures = snapshot.Entries.Where(e => e.Status != AnalyticsBatchEntryStatus.Succeeded)
            .Take(12).Select(e =>
                $"#{e.Match.MatchIndex} seed={e.Match.Seed} {e.Match.PlayerOneFighterId} vs " +
                $"{e.Match.PlayerTwoFighterId} ({e.Match.Difficulty}, opener={e.Match.OpeningPlayerIndex}): " +
                $"entry={e.Status}, run={e.RunResult?.Status}, ticks={e.RunResult?.TickCount}, " +
                $"host={e.RunResult?.LastHostOutcome}, automatic={e.RunResult?.LastAutomaticOutcome}, " +
                $"command={e.RunResult?.LastCommandOutcome}, failure={e.FailureType ?? e.RunResult?.FailureType}, " +
                $"cleanup={e.RunResult?.CleanupFailureType}");
        return $"status={snapshot.Status}, attempted={snapshot.AttemptedCount}, " +
            $"successful={snapshot.SuccessfulCount}, failed={snapshot.FailedCount}, pending={snapshot.PendingCount}\n" +
            string.Join("\n", failures);
    }

    private static AnalyticsBatchExecutionSnapshot Run(AnalyticsBatchCoordinator coordinator)
    {
        // Eight matches per advance; the upper bound follows the planned
        // entry count. Cleanup retries never create a new fixture.
        var snapshot = coordinator.LastSnapshot;
        int advanceLimit = snapshot.Plan.MatchCount + 1;
        for (int i = 0; i < advanceLimit && !snapshot.IsTerminal; i++)
        {
            snapshot = coordinator.Advance(8);
            for (int retry = 0; retry < 4 &&
                 snapshot.Status == AnalyticsBatchExecutionStatus.CleanupPending; retry++)
                snapshot = coordinator.RetryCleanup();

            Assert.That(snapshot.Status,
                Is.EqualTo(AnalyticsBatchExecutionStatus.Paused)
                    .Or.EqualTo(AnalyticsBatchExecutionStatus.Completed)
                    .Or.EqualTo(AnalyticsBatchExecutionStatus.StoppedOnFailure),
                Diagnostics(snapshot));
        }
        Assert.That(snapshot.IsTerminal, Is.True, Diagnostics(snapshot));
        Assert.That(snapshot.PendingCount, Is.Zero, Diagnostics(snapshot));
        return snapshot;
    }

    private static void AssertComplete(AnalyticsBatchExecutionSnapshot snapshot, int count)
    {
        Assert.That(snapshot.AllSucceeded, Is.True, Diagnostics(snapshot));
        Assert.That(snapshot.SuccessfulCount, Is.EqualTo(count));
        Assert.That(snapshot.AttemptedCount, Is.EqualTo(count));
        Assert.That(snapshot.NotAttemptedCount, Is.Zero);
        Assert.That(snapshot.AcceptedCaptureCount, Is.EqualTo(count));
        Assert.That(snapshot.CompletedCaptureCount, Is.EqualTo(count));
        Assert.That(snapshot.AbortedCaptureCount, Is.Zero);
        Assert.That(snapshot.PartialCaptureCount, Is.Zero);
        Assert.That(snapshot.Entries.Select(e => e.AcceptedCapture.MatchId).Distinct().Count(), Is.EqualTo(count));
        foreach (var row in snapshot.Entries)
        {
            var capture = row.AcceptedCapture;
            Assert.That(row.RunResult.FinalMatchStatus, Is.EqualTo(MatchStatus.Completed));
            Assert.That(capture.HasProcessingFault, Is.False);
            Assert.That(capture.LastFullyProcessedSequence, Is.EqualTo(capture.LastSequenceNumber));
            Assert.That(capture.EventTally.GetCount(GameplayEventType.MatchCompleted), Is.EqualTo(1));
            Assert.That(capture.EventTally.GetCount(GameplayEventType.MatchAborted), Is.Zero);
            Assert.That(capture.FinalizedMatch.CompletedRecord, Is.Not.Null);
        }
    }

    private static AnalyticsBalanceAnalysisResult AssertArchive(
        AnalyticsBatchExecutionSnapshot snapshot, AnalyticsSettings policy,
        string path, bool includeReports, int successfulCount)
    {
        var publisher = new AnalyticsBatchPublisher(path, policy);
        var publication = publisher.Publish(snapshot, includeReports);
        Assert.That(publication.Status, Is.EqualTo(AnalyticsBatchPublicationStatus.Published),
            $"capture={publication.CaptureFailure}, report={publication.ReportFailure}, rejected={publication.RejectedMatchIndex}");
        Assert.That(publication.StoredCaptureCount, Is.EqualTo(snapshot.AcceptedCaptureCount));
        Assert.That(publication.BalanceEligibleCount, Is.EqualTo(successfulCount));
        Assert.That(File.Exists(System.IO.Path.Combine(publication.PublishedDirectory,
            AnalyticsBatchPublisher.ManifestFileName)), Is.True);
        if (includeReports)
        {
            Assert.That(File.Exists(System.IO.Path.Combine(publication.PublishedDirectory,
                AnalyticsBatchPublisher.EntriesCsvFileName)), Is.True);
            foreach (var folder in new[]
            {
                AnalyticsBatchPublisher.RawJsonDirectory, AnalyticsBatchPublisher.RawCsvDirectory,
                AnalyticsBatchPublisher.BalanceJsonDirectory, AnalyticsBatchPublisher.BalanceCsvDirectory
            })
            {
                var reportFolder = System.IO.Path.Combine(publication.PublishedDirectory, folder);
                Assert.That(Directory.Exists(reportFolder), Is.True, folder);
                Assert.That(Directory.GetFiles(reportFolder).Length, Is.GreaterThan(0), folder);
            }
        }

        var storage = new AnalyticsLocalStorage(System.IO.Path.Combine(publication.PublishedDirectory,
            AnalyticsBatchPublisher.CapturesDirectory), policy);
        // Only accepted successful entries are balance eligible, even when a
        // bounded stop happened to finalize during recovery.
        var eligible = snapshot.Entries.Where(e => e.Status == AnalyticsBatchEntryStatus.Succeeded)
            .Select(e => e.AcceptedCapture.MatchId).ToArray();
        var analysis = new AnalyticsBalanceAnalyzer(storage).Analyze(AnalyticsRecordQuery.ForMatchIds(eligible));
        Assert.That(analysis.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
        Assert.That(analysis.Issues, Is.Empty);
        Assert.That(analysis.MatchedRecordCount, Is.EqualTo(successfulCount));
        Assert.That(analysis.CompletedCaptureCount, Is.EqualTo(successfulCount));
        Assert.That(analysis.GroupedCaptureCount, Is.EqualTo(successfulCount));
        Assert.That(analysis.ExcludedCaptureCount, Is.Zero);
        Assert.That(analysis.AbortedCaptureCount, Is.Zero);
        Assert.That(analysis.PartialCaptureCount, Is.Zero);
        Assert.That(analysis.Cohorts.Sum(c => c.WinRateDenominator), Is.EqualTo(successfulCount));
        Assert.That(analysis.Cohorts.Sum(c => c.PlayerOneWins + c.PlayerTwoWins), Is.EqualTo(successfulCount));
        Assert.That(analysis.Cohorts.Sum(c => c.MatchMetrics.CompletedLengthSampleCount), Is.EqualTo(successfulCount));
        Assert.That(analysis.Cohorts.SelectMany(c => c.MatchIds), Is.EquivalentTo(eligible));
        return analysis;
    }

    // A full ordered-seat x opener matrix for every profile. Each profile's
    // plan is independently seeded and archived, avoiding a giant report.
    [TestCase(AIDifficulty.Easy)]
    [TestCase(AIDifficulty.Medium)]
    [TestCase(AIDifficulty.Hard)]
    [Category("ReleaseStress")]
    public void FullDifficultyMatrix_CompletesAndReloadsAll128Matches(AIDifficulty difficulty)
    {
        var content = Content();
        var plan = ReleaseBatchFactory.CreatePlan(content, new[] { difficulty }, 1, BaseSeed,
            "2027-test", "1.1", "1.1.0");
        Assert.That(plan.MatchCount, Is.EqualTo(128));
        var policy = Policy();
        var coordinator = ReleaseBatchFactory.CreateCoordinator(content, plan, policy, continueOnFailure: true);
        var snapshot = Run(coordinator);
        AssertComplete(snapshot, 128);

        using var archive = new TemporaryArchive();
        var analysis = AssertArchive(snapshot, policy, archive.Path, includeReports: false, successfulCount: 128);
        Assert.That(analysis.Cohorts.Count, Is.EqualTo(128));
        foreach (var cohort in analysis.Cohorts)
        {
            Assert.That(cohort.CompletedCount, Is.EqualTo(1));
            Assert.That(cohort.Key.IsAutomatedPlaytest, Is.True);
            Assert.That(cohort.Key.PlayerOneAIDifficulty, Is.EqualTo(difficulty.ToString()));
            Assert.That(cohort.Key.PlayerTwoAIDifficulty, Is.EqualTo(difficulty.ToString()));
            Assert.That(cohort.Key.CardDatabaseRevision, Is.EqualTo(content.CardDatabase.DataRevision));
        }
        // Each fighter appears in 16 fixtures per seat, including mirrors.
        foreach (var fighter in plan.FighterIds)
        {
            Assert.That(analysis.Cohorts.Count(c => c.Key.PlayerOneFighterId == fighter), Is.EqualTo(16));
            Assert.That(analysis.Cohorts.Count(c => c.Key.PlayerTwoFighterId == fighter), Is.EqualTo(16));
        }
        long turns = analysis.Cohorts.Sum(c => c.MatchMetrics.TotalTurns);
        long rounds = analysis.Cohorts.Sum(c => c.MatchMetrics.TotalRounds);
        int openingWins = analysis.Cohorts.Sum(c => c.OpeningSeatWins);
        UnityEngine.Debug.Log($"[SK Release Stress] {difficulty}: 128/128 complete; " +
            $"opening wins={openingWins}/128; mean turns={turns / 128.0:F2}; " +
            $"mean rounds={rounds / 128.0:F2}; ticks={snapshot.TotalTicks}.");
    }

    private static AnalyticsBatchPlan SmallPlan()
        => AnalyticsBatchPlan.Create(new[] { "fighter_abraxas" }, new[] { AIDifficulty.Easy },
            1, BaseSeed, "2027-test", "1.1", "1.1.0");

    [Test]
    public void CompletedBatch_PublishesRawAndBalanceJsonAndCsv()
    {
        var policy = Policy();
        var snapshot = Run(ReleaseBatchFactory.CreateCoordinator(Content(), SmallPlan(), policy));
        AssertComplete(snapshot, 2);
        using var archive = new TemporaryArchive();
        var analysis = AssertArchive(snapshot, policy, archive.Path, includeReports: true, successfulCount: 2);
        Assert.That(analysis.Cohorts.Count, Is.EqualTo(2));
    }

    [Test]
    public void BoundedBatch_ArchivesAbortButExcludesItFromBalancePopulation()
    {
        var policy = Policy();
        var snapshot = Run(ReleaseBatchFactory.CreateCoordinator(Content(), SmallPlan(), policy, maximumTicks: 1));
        Assert.That(snapshot.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.StoppedOnFailure));
        Assert.That(snapshot.SuccessfulCount, Is.Zero);
        Assert.That(snapshot.AbortedCaptureCount, Is.EqualTo(1));
        using var archive = new TemporaryArchive();
        var analysis = AssertArchive(snapshot, policy, archive.Path, includeReports: true, successfulCount: 0);
        Assert.That(analysis.Cohorts, Is.Empty);
    }
}
