using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsPhase11FinalAcceptanceTests : MatchFoundationIntegrationFixture
{
    [TestCase(false)]
    [TestCase(true)]
    public void FinalAudit_DecisionClockConsumesOnlyCommittedDecisionAndSeparatesGreg(bool rollback)
    {
        var timing = new AnalyticsReactionDecisionTiming(10);
        timing.Transition(1, true, 10);
        timing.Transition(1, false, 20);
        if (rollback)
        {
            timing.Transition(1, true, 30); // prior choice did not commit
            timing.Transition(1, false, 50);
        }
        Assert.That(timing.Take(2), Is.Null); // foreign ID cannot consume
        Assert.That(timing.Take(1), Is.EqualTo(rollback ? 3d : 1d));
        Assert.That(timing.Take(1), Is.Null);
        timing.Transition(1, true, 60); // Greg, same window, next decision
        timing.Transition(1, false, 90);
        Assert.That(timing.Take(1), Is.EqualTo(3d));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FinalAudit_MissingOrRegressingDecisionClockIsUnknown(bool backwards)
    {
        var timing = new AnalyticsReactionDecisionTiming(10);
        timing.Transition(3, true, 10);
        if (backwards) timing.Transition(3, false, 9);
        Assert.That(timing.Take(3), Is.Null);
        timing.Transition(4, true, 20);
        timing.Transition(4, false, 20);
        Assert.That(timing.Take(4), Is.EqualTo(0d)); // measured zero is legitimate
    }

    [TestCase(-1, 1, 1d)]
    [TestCase(2, 1, 1d)]
    [TestCase(1, 1, -1d)]
    [TestCase(0, 1, 1d)]
    [TestCase(1, 1, double.NaN)]
    [TestCase(1, 1, double.PositiveInfinity)]
    public void FinalAudit_InvalidTimingEvidenceIsRejected(int count, int denominator, double mean)
    {
        Assert.That(AnalyticsReactionObservationStatistics.ValidDuration(count, denominator, mean), Is.False);
    }

    [Test]
    public void FinalAudit_DevelopmentBatchFingerprintPrivateTraceAndOrdinaryStorageAreSeparate()
    {
        string root = Path.Combine(Path.GetTempPath(), "SK-FinalAudit-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var catalog = new EffectCatalogTestFixture();
            var fighter = LoadFighter("Abraxas");
            var plan = AnalyticsBatchPlan.Create(new[] { fighter.FighterId }, new[] { AIDifficulty.Easy },
                1, 123, "final-audit", "rules", "phase-11");
            var policy = new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true,
                localExportEnabled: true, developmentHiddenHandDetailsRequested: true);
            var store = new AnalyticsLocalStorage(root, policy);
            var batch = new AnalyticsBatchCoordinator(plan, e => new MatchSettings(MatchMode.PlayerVsAI,
                MatchInputScheme.KeyboardMouse, e.Difficulty, e.Seed, Database, fighter, fighter,
                MatchSettings.DefaultReactionClaimDurationSeconds, catalog.Catalog), policy, store,
                continueOnFailure: true, maximumTicks: 1);
            var row = batch.Advance().Entries[0];
            var capture = row.AcceptedCapture;
            Assert.That(capture, Is.Not.Null);
            Assert.That(capture.FinalizedMatch.IsAborted, Is.True);
            Assert.That(capture.ActiveGameplayDuration, Is.Null); // synthetic clock is not real active time
            Assert.That(AnalyticsContentFingerprint.IsValid(capture.StartInfo.ContentFingerprint), Is.True);
            Assert.That(row.RunResult.DevelopmentTraceSaveResult, Is.EqualTo(AnalyticsSaveResult.Saved));
            Assert.That(store.Load(capture.MatchId, out _), Is.EqualTo(AnalyticsLoadResult.NotFound));
            Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));
            Assert.That(store.Save(capture), Is.EqualTo(AnalyticsSaveResult.AlreadyStored));
            Assert.That(store.Load(capture.MatchId, out var stored), Is.EqualTo(AnalyticsLoadResult.Loaded));
            Assert.That(stored.Capture.StartInfo.ContentFingerprint, Is.EqualTo(capture.StartInfo.ContentFingerprint));
            Assert.That(AnalyticsStorageCodec.TrySerialize(policy, capture, out var json), Is.True);
            Assert.That(json, Does.Not.Contain("OpeningHands").And.Not.Contain("HandsAfterPublication"));
            var raw = new AnalyticsExportBuilder(store).Build(AnalyticsExportFormat.Csv);
            Assert.That(raw.Status, Is.EqualTo(AnalyticsExportStatus.Success));
            Assert.That(raw.RecordCount, Is.EqualTo(1));
            Assert.That(raw.Files.Single(x => x.FileName == "match_start.csv").Content,
                Does.Contain(capture.StartInfo.ContentFingerprint));
            var balance = new AnalyticsBalanceAnalyzer(store).Analyze();
            Assert.That(balance.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
            Assert.That(balance.Cohorts.Single().MatchMetrics.CompletedLengthSampleCount, Is.Zero);
            Assert.That(balance.Cohorts.Single().MatchMetrics.ActiveDurationSampleCount, Is.Zero);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
