using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsBatchPlanIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class Callback : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> action;
        internal Callback(Action<GameplayEvent> action) { this.action = action; }
        public void OnGameplayEvent(GameplayEvent entry) => action(entry);
    }

    private static AnalyticsBatchPlan Plan(string[] ids, AIDifficulty difficulty, string game = "batch-game") =>
        AnalyticsBatchPlan.Create(ids, new[] { difficulty }, 1, 123, game, "batch-rules");

    [TestCase(AIDifficulty.Easy)]
    [TestCase(AIDifficulty.Medium)]
    [TestCase(AIDifficulty.Hard)]
    public void BatchPlan_ActualDevelopmentHostStartupMatchesEveryPlannedCell(AIDifficulty difficulty)
    {
        using var catalog = new EffectCatalogTestFixture();
        var assets = new[] { LoadFighter("Abraxas"), LoadFighter("Bones") };
        var ids = assets.Select(x => x.FighterId).ToArray();
        var plan = Plan(ids, difficulty);
        var foreignPlan = Plan(ids, difficulty);
        var matchIds = new System.Collections.Generic.HashSet<Guid>();
        foreach (var entry in plan.Matches)
        {
            var one = assets.Single(x => x.FighterId == entry.PlayerOneFighterId);
            var two = assets.Single(x => x.FighterId == entry.PlayerTwoFighterId);
            var settings = new MatchSettings(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse,
                entry.Difficulty, entry.Seed, Database, one, two,
                MatchSettings.DefaultReactionClaimDurationSeconds, catalog.Catalog);
            using var c = MatchController.CreateReactionAware(settings);
            using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true),
                plan.GameVersion, plan.RulesVersion);
            Assert.That(recorder.TryAttach(c), Is.True);
            Assert.That(c.InitializeMatch().Success, Is.True);
            var host = MatchDecisionHost.CreateDevelopmentBatch(c);
            Assert.That(host.IsDevelopmentBatch, Is.True);
            Assert.That(host.HumanPlayerId, Is.Null);
            Assert.That(recorder.TryInitializeParticipants(host), Is.True);
            Assert.That(plan.MatchesStartup(entry, recorder.StartInfo, recorder.Metadata), Is.True);
            Assert.That(plan.MatchesStartup(foreignPlan.Matches[entry.MatchIndex],
                recorder.StartInfo, recorder.Metadata), Is.False);
            Assert.That(plan.MatchesStartup(entry, recorder.StartInfo, null), Is.False);
            Assert.That(plan.MatchesStartup(entry, null, recorder.Metadata), Is.False);
            Assert.That(matchIds.Add(recorder.StartInfo.MatchId), Is.True);
            Assert.That(c.AbortMatch().Success, Is.True);
        }
        Assert.That(matchIds.Count, Is.EqualTo(8));
    }

    [Test]
    public void BatchPlan_NonAutomatedHumanHostCannotValidateAsAnExperiment()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Abraxas");
        var plan = Plan(new[] { fighter.FighterId }, AIDifficulty.Easy);
        var entry = plan.Matches[0];
        var settings = new MatchSettings(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse,
            entry.Difficulty, entry.Seed, Database, fighter, fighter,
            MatchSettings.DefaultReactionClaimDurationSeconds, catalog.Catalog);
        using var c = MatchController.CreateReactionAware(settings);
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true),
            plan.GameVersion, plan.RulesVersion);
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var host = new MatchDecisionHost(c,
            new LocalInputRouter(c, c.PlayerOne.PlayerId, LocalInputDevice.KeyboardMouse));
        Assert.That(recorder.TryInitializeParticipants(host), Is.True);
        Assert.That(recorder.Metadata.IsAutomatedPlaytest, Is.False);
        Assert.That(plan.MatchesStartup(entry, recorder.StartInfo, recorder.Metadata), Is.False);
        Assert.That(c.AbortMatch().Success, Is.True);
    }

    [Test]
    public void BatchPlan_WrongSeedOpeningVersionAndDifficultyCannotValidate()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Bones");
        var plan = Plan(new[] { fighter.FighterId }, AIDifficulty.Easy);
        var entry = plan.Matches[0];
        var settings = new MatchSettings(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse,
            entry.Difficulty, entry.Seed, Database, fighter, fighter,
            MatchSettings.DefaultReactionClaimDurationSeconds, catalog.Catalog);
        using var c = MatchController.CreateReactionAware(settings);
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true),
            plan.GameVersion, plan.RulesVersion);
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(recorder.TryInitializeParticipants(MatchDecisionHost.CreateDevelopmentBatch(c)), Is.True);
        Assert.That(plan.MatchesStartup(entry, recorder.StartInfo, recorder.Metadata), Is.True);
        Assert.That(plan.MatchesStartup(plan.Matches[1], recorder.StartInfo, recorder.Metadata), Is.False);
        var differentVersion = Plan(new[] { fighter.FighterId }, AIDifficulty.Easy, "different-game");
        Assert.That(differentVersion.MatchesStartup(differentVersion.Matches[0],
            recorder.StartInfo, recorder.Metadata), Is.False);
        var differentDifficulty = Plan(new[] { fighter.FighterId }, AIDifficulty.Hard);
        Assert.That(differentDifficulty.MatchesStartup(differentDifficulty.Matches[0],
            recorder.StartInfo, recorder.Metadata), Is.False);
        Assert.That(c.AbortMatch().Success, Is.True);
    }

    [Test]
    public void BatchPlan_PlanningIsDeferredDuringGameplayPublication()
    {
        var c = CreateMatch();
        bool attempted = false, rejected = false;
        var callback = new Callback(e =>
        {
            if (e.EventType != GameplayEventType.MatchStarted) return;
            attempted = true;
            try { Plan(new[] { "fighter_a" }, AIDifficulty.Easy); }
            catch (InvalidOperationException) { rejected = true; }
        });
        Assert.That(c.RegisterGameplayObserver(callback), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(attempted, Is.True);
        Assert.That(rejected, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
    }
}
