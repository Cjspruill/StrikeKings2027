using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private MatchController StartReactionBalanceMatch(EffectCatalogTestFixture catalog, AnalyticsRecorder recorder,
        bool strict, string firstFighter = "Abraxas")
    {
        var baseline = CreateSettings(firstFighter, "Bones", MatchMode.LocalPlayerVsPlayer, 123);
        var settings = new MatchSettings(baseline.Mode, baseline.InputScheme, baseline.Difficulty,
            baseline.Seed, baseline.CardDatabase, baseline.PlayerOneFighter, baseline.PlayerTwoFighter,
            3f, catalog.Catalog);
        var c = strict ? MatchController.CreateReactionAware(settings) : MatchController.Create(settings);
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        return c;
    }

    private static AnalyticsBalanceCohort AnalyzeReactionBalanceCapture(AnalyticsRecorder recorder)
    {
        string root = Path.Combine(Path.GetTempPath(), "StrikeKings-ReactionBalance-Actual-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AnalyticsLocalStorage(root, recorder.Settings);
            Assert.That(store.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
            var result = new AnalyticsBalanceAnalyzer(new AnalyticsLocalStorage(root,
                new AnalyticsSettings(localExportEnabled: true))).Analyze();
            Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
            var cohort = result.Cohorts.Single();
            Assert.That(cohort.CompletedWithFullRecordCount, Is.EqualTo(1));
            foreach (var row in cohort.ReactionSummaries)
            {
                Assert.That(row.StatisticsSampleCount, Is.EqualTo(1));
                Assert.That(row.ObservationSampleCount, Is.EqualTo(1));
                Assert.That(row.InconsistentObservationCount, Is.Zero);
            }
            return cohort;
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [TestCase(0d)]
    [TestCase(2.5d)]
    public void ReactionBalance_ActualClaimAndLateDeclinePreserveTiming(double elapsed)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true,
            localPersistenceEnabled: true), "balance-test", "rules-test");
        using var c = StartReactionBalanceMatch(catalog, r, true);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        // Local PvP requires pass-control readiness before the claim timer
        // starts. The older PvE helper asserts Available immediately and
        // therefore cannot open this window for a local match.
        Assert.That(c.PrepareOwnTurnReaction(owner.PlayerId, 102d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        var manager = c.Reactions;
        Assert.That(c.HasPendingReactionDecision, Is.True);
        Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
        int id = (int)manager.CurrentWindowId;
        const double readyAt = 105d;
        Assert.That(manager.TryConfirmReadiness(id, owner.PlayerId, readyAt), Is.True);
        Assert.That(AssertScheduledDecision(c, owner.PlayerId), Is.EqualTo(id));
        Assert.That(manager.TryClaim(id, owner.PlayerId, readyAt + elapsed), Is.True);
        Assert.That(c.Reactions.TryDecline(id, owner.PlayerId, 1000d), Is.True);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(1001d), Is.True);
        var loser = c.Match.GetOpponent(owner.PlayerId);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        var cohort = AnalyzeReactionBalanceCapture(r);
        var row = cohort.ReactionSummaries[EffectParticipantIndex(c, owner)];
        Assert.That(row.WindowsOffered, Is.EqualTo(1));
        Assert.That(row.WindowsClaimed, Is.EqualTo(1));
        Assert.That(row.WindowsDeclined, Is.Zero);
        Assert.That(row.DeclinedAfterClaim, Is.EqualTo(1));
        Assert.That(row.PostClaimDeclineRate, Is.EqualTo(1d));
        Assert.That(row.ClaimDurationSampleCount, Is.EqualTo(1));
        Assert.That(row.AverageClaimSeconds.Value, Is.EqualTo(elapsed).Within(1e-9));
        Assert.That(row.AverageSelectionSeconds, Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionBalance_ActualGregContinuationOrDeclineRetainsOneClaim(bool declineSecond)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true,
            localPersistenceEnabled: true), "balance-test", "rules-test");
        using var c = StartReactionBalanceMatch(catalog, r, false, "Greg");
        var owner = PrepareGregOwnTurn(c);
        ClearSchedulingFixtureHandSpecials(c);
        var first = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(c, owner, SpecialType.Calculate);
        var m = c.Reactions;
        // Greg uses the legacy opening path in this fixture, but local
        // ownership still requires explicit readiness. Preserve one claim
        // and the existing continuation behavior after readiness.
        Assert.That(m.OpenReaction(CreateManagerOwnContext(c), 100d), Is.EqualTo(ReactionOpenOutcome.Opened));
        Assert.That(m.CurrentState, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
        int id = (int)m.CurrentWindowId;
        Assert.That(m.TryConfirmReadiness(id, owner.PlayerId, 100d), Is.True);
        Assert.That(m.CurrentState, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(m.TryClaim(id, owner.PlayerId, 101d), Is.True);
        var a = m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, first));
        Assert.That(a.Success && a.WindowContinues, Is.True);
        if (declineSecond)
            Assert.That(m.TryDecline(id, owner.PlayerId, 102d), Is.True);
        else
        {
            var b = m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, second));
            Assert.That(b.Success, Is.True);
            Assert.That(b.WindowContinues, Is.False);
        }
        Assert.That(m.TryConsumeClosure(id, out _), Is.True);
        var loser = c.Match.GetOpponent(owner.PlayerId);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        var row = AnalyzeReactionBalanceCapture(r).ReactionSummaries[0];
        Assert.That(row.FighterId, Is.EqualTo(r.CaptureClosure.Metadata.PlayerOne.FighterId));
        Assert.That(row.WindowsOffered, Is.EqualTo(1));
        Assert.That(row.WindowsClaimed, Is.EqualTo(1));
        Assert.That(row.ReactionsSubmitted, Is.EqualTo(declineSecond ? 1 : 2));
        Assert.That(row.ReactionsResolved, Is.EqualTo(declineSecond ? 1 : 2));
        Assert.That(row.WindowsWithAdditionalSelections, Is.EqualTo(declineSecond ? 0 : 1));
        Assert.That(row.AdditionalReactionsSubmitted, Is.EqualTo(declineSecond ? 0 : 1));
        Assert.That(row.AdditionalReactionsResolved, Is.EqualTo(declineSecond ? 0 : 1));
        Assert.That(row.DeclinedAfterClaim, Is.EqualTo(declineSecond ? 1 : 0));
        Assert.That(row.ClaimDurationSampleCount, Is.EqualTo(1));
        Assert.That(row.AverageClaimSeconds.Value, Is.EqualTo(1d).Within(1e-9));
        Assert.That(row.ClaimRate, Is.EqualTo(1d));
        Assert.That(row.ReactionResolutionRate, Is.EqualTo(1d));
    }
}
