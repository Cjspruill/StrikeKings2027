using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(0)]
    [TestCase(1)]
    public void CardBalance_ActualOverkillPreservesCardIdentityAndActualDamage(int openingSeat)
    {
        int seed = Enumerable.Range(0, 1000).First(x => new Random(x).Next(0, 2) == openingSeat);
        using var c = MatchController.Create(CreateSettings("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer, seed));
        using var recorder = new AnalyticsRecorder(
            new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true),
            "balance-test", "rules-test");
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var defender = c.Match.GetOpponent(attacker.PlayerId);
        int before = defender.Durability.CurrentDurability;
        var selection = PrepareDamageSequence(c, attacker, 1000);
        string id = c.ZoneManager.GetCard(selection.Selections[0].CardInstanceId).CardId;
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, attack);
        Assert.That(recorder.CaptureClosure, Is.Not.Null);
        Assert.That(recorder.CaptureClosure.FinalizedMatch.IsCompleted, Is.True);
        string root = Path.Combine(Path.GetTempPath(), "StrikeKings-CardBalance-Actual-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AnalyticsLocalStorage(root, recorder.Settings);
            Assert.That(store.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
            var result = new AnalyticsBalanceAnalyzer(new AnalyticsLocalStorage(root,
                new AnalyticsSettings(localExportEnabled: true))).Analyze();
            Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
            var cohort = result.Cohorts.Single();
            var row = cohort.CardSummaries.Single(x => x.PlayerIndex == openingSeat && x.CardId == id);
            Assert.That(cohort.CardStatisticsSampleCount, Is.EqualTo(1));
            Assert.That(row.TimesPlayed, Is.EqualTo(1));
            Assert.That(row.TimesResolved, Is.EqualTo(1));
            Assert.That(row.AttacksAttempted, Is.EqualTo(1));
            Assert.That(row.AttacksLanded, Is.EqualTo(1));
            Assert.That(row.DamageDealt, Is.EqualTo(before));
            Assert.That(row.ContactRate, Is.EqualTo(1d));
            Assert.That(row.AverageDamagePerRecordedContact, Is.EqualTo((double)before));
            Assert.That(row.WinsWhenPlayed, Is.EqualTo(1));
            Assert.That(row.PlayedWinRate, Is.EqualTo(1d));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Test]
    public void CardBalance_DevelopmentHumanAndDifficultyCohortsRemainIsolated()
    {
        string root = Path.Combine(Path.GetTempPath(), "StrikeKings-CardBalance-Roles-" + Guid.NewGuid().ToString("N"));
        var policy = new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true);
        try
        {
            var store = new AnalyticsLocalStorage(root, policy);
            // All three captures have the same fighters, seed and revisions.
            // Human/AI, development AI/AI and difficulty remain separate.
            foreach (var configuration in new[] { (0, AIDifficulty.Easy), (-1, AIDifficulty.Easy), (-1, AIDifficulty.Hard) })
            {
                using var catalog = new EffectCatalogTestFixture();
                var baseline = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
                using var c = MatchController.CreateReactionAware(new MatchSettings(baseline.Mode,
                    MatchInputScheme.KeyboardMouse, configuration.Item2, baseline.Seed, baseline.CardDatabase,
                    baseline.PlayerOneFighter, baseline.PlayerTwoFighter, baseline.ReactionClaimDurationSeconds,
                    catalog.Catalog));
                using var r = new AnalyticsRecorder(policy, "balance-test", "rules-test");
                Assert.That(r.TryAttach(c), Is.True);
                Assert.That(c.InitializeMatch().Success, Is.True);
                var host = configuration.Item1 < 0 ? MatchDecisionHost.CreateDevelopmentBatch(c) :
                    new MatchDecisionHost(c, new LocalInputRouter(c, c.PlayerOne.PlayerId, LocalInputDevice.KeyboardMouse));
                Assert.That(r.TryInitializeParticipants(host), Is.True);
                var owner = EnterReactionAuthorityAttackPhase(c);
                var loser = c.Match.GetOpponent(owner.PlayerId);
                var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
                Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
                Assert.That(store.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
            }
            var result = new AnalyticsBalanceAnalyzer(new AnalyticsLocalStorage(root,
                new AnalyticsSettings(localExportEnabled: true))).Analyze();
            Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
            Assert.That(result.Cohorts.Count, Is.EqualTo(3));
            Assert.That(result.Cohorts.Count(x => x.Key.IsAutomatedPlaytest), Is.EqualTo(2));
            foreach (var cohort in result.Cohorts)
            {
                Assert.That(cohort.CardStatisticsSampleCount, Is.EqualTo(1));
                Assert.That(cohort.CardSummaries, Is.Not.Empty);
                Assert.That(cohort.CardSummaries.All(x => x.ObservedMatchCount == 1), Is.True);
                foreach (var row in cohort.CardSummaries.Where(x => x.PlayerIndex == 1))
                {
                    Assert.That(row.ControllerType, Is.EqualTo("AI"));
                    Assert.That(row.AIDifficulty, Is.EqualTo(cohort.Key.PlayerTwoAIDifficulty));
                }
            }
            var hard = result.Cohorts.Single(x => x.Key.IsAutomatedPlaytest && x.Key.PlayerTwoAIDifficulty == "Hard");
            Assert.That(hard.CardSummaries.All(x => x.AIDifficulty == "Hard"), Is.True);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
