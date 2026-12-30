using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static AnalyticsBalanceCohort AnalyzeEffectBalanceCapture(AnalyticsRecorder recorder)
    {
        string root = Path.Combine(Path.GetTempPath(), "StrikeKings-EffectBalance-Actual-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AnalyticsLocalStorage(root, recorder.Settings);
            Assert.That(store.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
            var result = new AnalyticsBalanceAnalyzer(new AnalyticsLocalStorage(root,
                new AnalyticsSettings(localExportEnabled: true))).Analyze();
            Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
            var cohort = result.Cohorts.Single();
            Assert.That(cohort.CompletedWithFullRecordCount, Is.EqualTo(1));
            Assert.That(cohort.EffectStatisticsSampleCount, Is.EqualTo(1));
            Assert.That(cohort.EffectAttributionSampleCount, Is.EqualTo(1));
            Assert.That(cohort.InconsistentEffectAttributionCount, Is.Zero);
            return cohort;
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [TestCase(0)]
    [TestCase(1)]
    public void EffectBalance_ActualRefreshAndTerminalExpiryRetainAffectedSeat(int openingSeat)
    {
        int seed = Enumerable.Range(0, 1000).First(x => new Random(x).Next(0, 2) == openingSeat);
        using var catalog = new EffectCatalogTestFixture();
        using var c = MatchController.Create(CreateSettings("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer, seed));
        using var recorder = new AnalyticsRecorder(
            new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true),
            "balance-test", "rules-test");
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = BeginTurn(c);
        EnterAttackPhase(c);
        var flow = catalog.GetSpecial(SpecialType.Flow);
        var first = new EffectInstance(10000, owner.PlayerId, owner.PlayerId, flow, c.TurnNumber, c.RoundNumber);
        var next = new EffectInstance(10001, owner.PlayerId, owner.PlayerId, flow, c.TurnNumber, c.RoundNumber);
        Assert.That(owner.Effects.TryApplyEffect(first), Is.EqualTo(EffectSlotChangeOutcome.Applied));
        Assert.That(owner.Effects.TryApplyEffect(next), Is.EqualTo(EffectSlotChangeOutcome.Refreshed));
        var loser = c.Match.GetOpponent(owner.PlayerId);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        var cohort = AnalyzeEffectBalanceCapture(recorder);
        var row = cohort.EffectSummaries.Single();
        Assert.That(row.TargetPlayerIndex, Is.EqualTo(openingSeat));
        Assert.That(row.IsTargetOpeningSeat, Is.True);
        Assert.That(row.EffectId, Is.EqualTo("Special:Flow"));
        Assert.That(row.Metrics.TimesApplied, Is.EqualTo(1));
        Assert.That(row.Metrics.TimesRefreshed, Is.EqualTo(1));
        Assert.That(row.Metrics.TimesExpired, Is.EqualTo(1));
        Assert.That(row.Metrics.TimesRemoved, Is.Zero);
        Assert.That(row.Metrics.TotalActivations, Is.EqualTo(2));
        Assert.That(row.Metrics.TriggeredWinRate, Is.Null);
        var origin = cohort.EffectAttributionSummaries.Single();
        Assert.That(origin.SourcePlayerIndex, Is.EqualTo(openingSeat));
        Assert.That(origin.HasSourceCard, Is.False);
        Assert.That(origin.Metrics.TimesExpired, Is.EqualTo(1));
    }

    [TestCase(SpecialType.DigDeep)]
    [TestCase(SpecialType.SecondWind)]
    public void EffectBalance_ActualImmediateSpecialRetainsCardProvenance(SpecialType special)
    {
        using var catalog = new EffectCatalogTestFixture();
        var baseline = CreateSettings("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer, 123);
        var settings = new MatchSettings(baseline.Mode, baseline.InputScheme, baseline.Difficulty,
            baseline.Seed, baseline.CardDatabase, baseline.PlayerOneFighter, baseline.PlayerTwoFighter,
            baseline.ReactionClaimDurationSeconds, catalog.Catalog);
        using var c = MatchController.Create(settings);
        using var recorder = new AnalyticsRecorder(
            new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true),
            "balance-test", "rules-test");
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = BeginTurn(c);
        if (special == SpecialType.SecondWind) owner.Durability.ApplyDamage(15);
        var card = PrepareActualSpecialCard(c, owner, special);
        ResolveActualOpenSpecial(c, catalog, owner, card, special);
        EnterAttackPhase(c);
        var loser = c.Match.GetOpponent(owner.PlayerId);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        var cohort = AnalyzeEffectBalanceCapture(recorder);
        var row = cohort.EffectSummaries.Single();
        Assert.That(row.EffectId, Is.EqualTo("Special:" + special));
        Assert.That(row.TargetPlayerIndex, Is.EqualTo(EffectParticipantIndex(c, owner)));
        Assert.That(row.Metrics.TotalActivations, Is.Zero);
        Assert.That(row.Metrics.TimesTriggered, Is.EqualTo(1));
        Assert.That(row.Metrics.TimesExpired, Is.Zero);
        Assert.That(row.Metrics.TriggersPerActivation, Is.Null);
        Assert.That(row.Metrics.TriggeredWinRate, Is.EqualTo(1d));
        var origin = cohort.EffectAttributionSummaries.Single();
        Assert.That(origin.SourceCardId, Is.EqualTo(card.CardId));
        Assert.That(origin.SourcePlayerIndex, Is.EqualTo(row.TargetPlayerIndex));
        Assert.That(origin.Metrics.TimesTriggered, Is.EqualTo(1));
    }
}
