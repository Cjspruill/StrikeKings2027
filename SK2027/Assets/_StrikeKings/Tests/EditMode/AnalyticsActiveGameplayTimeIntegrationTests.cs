using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsActiveGameplayTimeIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsSettings Policy() => new AnalyticsSettings(collectionEnabled: true,
        localPersistenceEnabled: true, localExportEnabled: true);

    [TestCase(false, false, 10)]
    [TestCase(true, false, 4)]
    [TestCase(false, true, 4)]
    [TestCase(true, true, 4)]
    public void ActiveTime_IndependentAndOverlappingPausesCountOnlyOnce(bool decision, bool session, int expected)
    {
        var a = new AnalyticsActiveTimeAccumulator(10);
        a.Start(100);
        Assert.That(a.SetDecisionPause(120, decision), Is.True);
        Assert.That(a.SetSessionSuspended(120, session), Is.True);
        Assert.That(a.SetDecisionPause(180, false), Is.True);
        Assert.That(a.SetSessionSuspended(180, false), Is.True);
        Assert.That(a.Finish(200), Is.EqualTo(TimeSpan.FromSeconds(expected)));
    }

    [Test]
    public void ActiveTime_GregAndExternalSuspensionHaveSeparateIntervals()
    {
        var a = new AnalyticsActiveTimeAccumulator(10);
        a.Start(0);
        a.SetDecisionPause(10, true);
        a.SetSessionSuspended(20, true);
        a.SetDecisionPause(30, false); // first selection
        a.SetSessionSuspended(40, false);
        a.SetDecisionPause(50, true); // Greg continuation
        a.SetDecisionPause(60, true); // repeated signal is idempotent
        a.SetDecisionPause(70, false);
        Assert.That(a.Finish(100), Is.EqualTo(TimeSpan.FromSeconds(5)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ActiveTime_ClosingWhilePausedExcludesRemainingInterval(bool decision)
    {
        var a = new AnalyticsActiveTimeAccumulator(10);
        a.Start(10);
        if (decision) a.SetDecisionPause(20, true);
        else a.SetSessionSuspended(20, true);
        Assert.That(a.Finish(100), Is.EqualTo(TimeSpan.FromSeconds(1)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ActiveTime_InvalidClockDoesNotProduceEvidence(bool backwards)
    {
        var a = new AnalyticsActiveTimeAccumulator(10);
        if (backwards)
        {
            a.Start(40);
            Assert.That(a.SetDecisionPause(30, true), Is.False);
        }
        Assert.That(a.Finish(100), Is.Null);
    }

    private MatchController Create() => MatchController.Create(CreateSettings("Abraxas", "Bones",
        MatchMode.LocalPlayerVsPlayer, 123));

    private static void Complete(MatchController c)
    {
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
        var damage = c.PlayerTwo.ResourceResolver.TryApplyDamage(c.PlayerTwo.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(c.PlayerTwo, damage).IsMatchCompleted, Is.True);
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public void ActiveTime_RealTerminalRoundTripAndLegacyUnknown(bool enabled, bool completed)
    {
        using var c = Create();
        using var r = new AnalyticsRecorder(Policy(), "game", "rules");
        Assert.That(r.TryAttach(c), Is.True);
        if (enabled) Assert.That(r.TryEnableActiveGameplayTiming(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        if (enabled)
        {
            Assert.That(r.TrySetGameplaySessionSuspended(c, true), Is.True);
            Assert.That(r.TrySetGameplaySessionSuspended(c, false), Is.True);
        }
        if (completed) Complete(c);
        else Assert.That(c.AbortMatch().Success, Is.True);
        var capture = r.CaptureClosure;
        Assert.That(capture.ActiveGameplayDuration.HasValue, Is.EqualTo(enabled));
        if (enabled)
        {
            Assert.That(capture.ActiveGameplayDuration.Value, Is.GreaterThanOrEqualTo(TimeSpan.Zero));
            Assert.That(capture.ActiveGameplayDuration.Value, Is.LessThanOrEqualTo(capture.CapturedElapsedDuration.Value));
        }
        Assert.That(AnalyticsStorageIntegrationTests.RoundTrip(capture).Capture.ActiveGameplayDuration,
            Is.EqualTo(capture.ActiveGameplayDuration));
        Assert.That(r.TrySetGameplaySessionSuspended(c, true), Is.False);
        Assert.That(r.TryEnableActiveGameplayTiming(c), Is.False);
        r.Dispose();
        Assert.That(r.CaptureClosure.ActiveGameplayDuration, Is.EqualTo(capture.ActiveGameplayDuration));
    }

    [Test]
    public void ActiveTime_ForeignMatchLateEnableAndUnobservedPrefixRejected()
    {
        using var c = Create();
        using var other = Create();
        using var r = new AnalyticsRecorder(Policy());
        Assert.That(r.TryEnableActiveGameplayTiming(c), Is.False);
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(r.TryEnableActiveGameplayTiming(other), Is.False);
        Assert.That(r.TryEnableActiveGameplayTiming(c), Is.True);
        Assert.That(r.TryEnableActiveGameplayTiming(c), Is.False);
        Assert.That(r.TrySetGameplaySessionSuspended(c, true), Is.False);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(r.TrySetGameplaySessionSuspended(other, true), Is.False);
        Assert.That(r.TryDetach(), Is.True);
        Assert.That(r.CaptureClosure.ActiveGameplayDuration, Is.Null);
        Assert.That(r.TrySetGameplaySessionSuspended(c, true), Is.False);
    }

    [TestCase(-1L)]
    [TestCase(long.MaxValue)]
    public void ActiveTime_MalformedStoredDurationRejected(long invalid)
    {
        using var c = Create();
        using var r = new AnalyticsRecorder(Policy());
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(r.TryEnableActiveGameplayTiming(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), r.CaptureClosure, out var json), Is.True);
        string actual = "\"ActiveGameplayTicks\":" + r.CaptureClosure.ActiveGameplayDuration.Value.Ticks.ToString(CultureInfo.InvariantCulture);
        Assert.That(json, Does.Contain(actual));
        string altered = json.Replace(actual, "\"ActiveGameplayTicks\":" + invalid.ToString(CultureInfo.InvariantCulture));
        Assert.That(AnalyticsStorageCodec.TryDeserialize(altered, out _), Is.False);
    }

    [Test]
    public void ActiveTime_OnlyCompletedMeasuredSamplesEnterAverageAndExports()
    {
        string path = Path.Combine(Path.GetTempPath(), "SK-ActiveTime-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AnalyticsLocalStorage(path, Policy());
            TimeSpan measured = TimeSpan.Zero;
            for (int i = 0; i < 3; i++)
            {
                using var c = Create();
                using var r = new AnalyticsRecorder(Policy(), "game", "rules");
                Assert.That(r.TryAttach(c), Is.True);
                if (i != 1) Assert.That(r.TryEnableActiveGameplayTiming(c), Is.True);
                Assert.That(c.InitializeMatch().Success, Is.True);
                if (i == 2) Assert.That(c.AbortMatch().Success, Is.True);
                else Complete(c);
                if (i == 0) measured = r.CaptureClosure.ActiveGameplayDuration.Value;
                Assert.That(store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
            }
            var analyzed = new AnalyticsBalanceAnalyzer(store).Analyze();
            Assert.That(analyzed.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
            var metrics = analyzed.Cohorts.Single().MatchMetrics;
            Assert.That(metrics.CompletedLengthSampleCount, Is.EqualTo(2));
            Assert.That(metrics.ActiveDurationSampleCount, Is.EqualTo(1));
            Assert.That(metrics.AverageActiveSeconds, Is.EqualTo(measured.TotalSeconds));
            var csv = new AnalyticsExportBuilder(store).Build(AnalyticsExportFormat.Csv);
            Assert.That(csv.Status, Is.EqualTo(AnalyticsExportStatus.Success));
            Assert.That(csv.Files.Single(x => x.FileName == "matches.csv").Content, Does.Contain("ActiveGameplayTicks"));
            var report = new AnalyticsBalanceReportBuilder(store).Build(AnalyticsExportFormat.Csv);
            Assert.That(report.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    }
}
