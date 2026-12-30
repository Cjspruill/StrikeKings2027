using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using UnityEditor;
using UnityEngine;

public class AnalyticsBatchMatchRunnerIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class Callback : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> action;
        internal Callback(Action<GameplayEvent> action) { this.action = action; }
        public void OnGameplayEvent(GameplayEvent entry) => action(entry);
    }

    private static AnalyticsSettings Policy() => new AnalyticsSettings(collectionEnabled: true);

    private static AnalyticsBatchPlan Plan(FighterData one, FighterData two, AIDifficulty difficulty = AIDifficulty.Easy)
    {
        return AnalyticsBatchPlan.Create(new[] { one.FighterId, two.FighterId }.Distinct(StringComparer.Ordinal),
            new[] { difficulty }, 1, 123, "runner-game", "runner-rules");
    }

    private static AnalyticsBatchMatchPlan Entry(AnalyticsBatchPlan plan, FighterData one, FighterData two,
        int opening = 0) => plan.Matches.Single(x => x.PlayerOneFighterId == one.FighterId &&
            x.PlayerTwoFighterId == two.FighterId && x.OpeningPlayerIndex == opening);

    private MatchSettings Settings(AnalyticsBatchMatchPlan entry, FighterData one, FighterData two,
        EffectDefinitionCatalog catalog, int? seed = null, AIDifficulty? difficulty = null,
        MatchInputScheme input = MatchInputScheme.KeyboardMouse, float duration = MatchSettings.DefaultReactionClaimDurationSeconds)
    {
        return new MatchSettings(MatchMode.PlayerVsAI, input, difficulty ?? entry.Difficulty,
            seed ?? entry.Seed, Database, one, two, duration, catalog);
    }

    private void ConfigureFixtureAttacks()
    {
        // The base fixture creates synthetic card definitions by ID; make
        // their combat values explicit so the natural-match tests are not
        // dependent on default ScriptableObject field values.
        foreach (var attack in CatalogDefinitions.OfType<AttackCardData>())
        {
            var serialized = new SerializedObject(attack);
            serialized.FindProperty("energyCost").intValue = 0;
            serialized.FindProperty("accuracy").intValue = 0;
            serialized.FindProperty("damage").intValue = 5;
            serialized.FindProperty("eligibleTiers").intValue =
                (int)(AttackTier.Tier1 | AttackTier.Tier2 | AttackTier.Tier3);
            serialized.FindProperty("finisherType").intValue = (int)FinisherType.None;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void AssertClosed(AnalyticsBatchMatchRunner runner, AnalyticsBatchMatchResult result)
    {
        Assert.That(result.CleanupPending, Is.False, result.CleanupFailureType);
        Assert.That(runner.HasPendingCleanup, Is.False);
        Assert.That(result.Capture, Is.Not.Null);
        Assert.That(result.Capture.HasStarted, Is.True);
        Assert.That(result.Capture.HasProcessingFault, Is.False);
        Assert.That(result.Capture.FinalizedMatch, Is.Not.Null);
        Assert.That(result.Capture.LastFullyProcessedSequence, Is.EqualTo(result.Capture.LastSequenceNumber));
        Assert.That(result.Capture.Metadata.IsAutomatedPlaytest, Is.True);
        Assert.That(result.Capture.Metadata.PlayerOne.ControllerType, Is.EqualTo("AI"));
        Assert.That(result.Capture.Metadata.PlayerTwo.ControllerType, Is.EqualTo("AI"));
        Assert.That(runner.TryCleanup(), Is.True);
        Assert.That(runner.LastResult, Is.SameAs(result));
    }

    [TestCase(AIDifficulty.Easy, 0)]
    [TestCase(AIDifficulty.Medium, 1)]
    [TestCase(AIDifficulty.Hard, 0)]
    public void BatchRunner_ActualHostOneTickThenAuthoritativeAbort(AIDifficulty difficulty, int opening)
    {
        using var catalog = new EffectCatalogTestFixture();
        var one = LoadFighter("Abraxas"); var two = LoadFighter("Bones");
        var plan = Plan(one, two, difficulty); var entry = Entry(plan, one, two, opening);
        var runner = new AnalyticsBatchMatchRunner();
        var result = runner.Run(plan, entry, Settings(entry, one, two, catalog.Catalog), Policy(), maximumTicks: 1);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchMatchStatus.TickLimitReached),
            result.FailureType ?? result.LastHostOutcome);
        Assert.That(result.TickCount, Is.EqualTo(1));
        Assert.That(result.RecoveryTickCount, Is.Zero);
        Assert.That(result.SyntheticElapsedSeconds, Is.Zero);
        Assert.That(result.AICommandCount, Is.EqualTo(1));
        Assert.That(result.FinalMatchStatus, Is.EqualTo(MatchStatus.Aborted));
        AssertClosed(runner, result);
        Assert.That(result.Capture.FinalizedMatch.IsAborted, Is.True);
        Assert.That(result.Capture.FinalizedMatch.WinnerPlayerIndex, Is.Null);
        Assert.That(result.Capture.EventTally.GetCount(GameplayEventType.MatchAborted), Is.EqualTo(1));
        Assert.That(result.Capture.EventTally.GetCount(GameplayEventType.MatchCompleted), Is.Zero);
        Assert.That(plan.MatchesStartup(entry, result.Capture.StartInfo, result.Capture.Metadata), Is.True);
    }

    [Test]
    public void BatchRunner_IdenticalPlanReplaysSyntheticClockAndAuthoritativePrefix()
    {
        using var catalog = new EffectCatalogTestFixture();
        ConfigureFixtureAttacks();
        var one = LoadFighter("Greg"); var two = LoadFighter("Bones");
        var plan = Plan(one, two); var entry = Entry(plan, one, two);
        var settings = Settings(entry, one, two, catalog.Catalog);
        var a = new AnalyticsBatchMatchRunner(); var b = new AnalyticsBatchMatchRunner();
        var first = a.Run(plan, entry, settings, Policy(), maximumTicks: 8);
        var second = b.Run(plan, entry, settings, Policy(), maximumTicks: 8);
        AssertClosed(a, first); AssertClosed(b, second);
        Assert.That(first.Status, Is.EqualTo(AnalyticsBatchMatchStatus.TickLimitReached));
        Assert.That(second.Status, Is.EqualTo(first.Status));
        Assert.That(second.Capture.MatchId, Is.Not.EqualTo(first.Capture.MatchId));
        Assert.That(second.TickCount, Is.EqualTo(first.TickCount));
        Assert.That(second.RecoveryTickCount, Is.EqualTo(first.RecoveryTickCount));
        Assert.That(second.AICommandCount, Is.EqualTo(first.AICommandCount));
        Assert.That(second.SyntheticElapsedSeconds, Is.EqualTo(first.SyntheticElapsedSeconds));
        Assert.That(first.SyntheticElapsedSeconds, Is.EqualTo(
            (first.TickCount + first.RecoveryTickCount - 1) * AnalyticsBatchMatchRunner.SyntheticTickSeconds));
        Assert.That(second.Capture.LastSequenceNumber, Is.EqualTo(first.Capture.LastSequenceNumber));
        Assert.That(second.Capture.LastObservedTurn, Is.EqualTo(first.Capture.LastObservedTurn));
        Assert.That(second.Capture.LastObservedRound, Is.EqualTo(first.Capture.LastObservedRound));
        foreach (GameplayEventType type in Enum.GetValues(typeof(GameplayEventType)))
            Assert.That(second.Capture.EventTally.GetCount(type), Is.EqualTo(first.Capture.EventTally.GetCount(type)), type.ToString());
    }

    [Test]
    public void BatchRunner_RealRulesCanReachTerminalVictoryWithoutManualCommands()
    {
        using var catalog = new EffectCatalogTestFixture();
        // Isolated low-durability fighter clones make an ordinary victory
        // reachable quickly. Never change the actual fighter assets.
        var one = UnityEngine.Object.Instantiate(LoadFighter("Abraxas"));
        var two = UnityEngine.Object.Instantiate(LoadFighter("Bones"));
        var runner = new AnalyticsBatchMatchRunner();
        try
        {
            ConfigureFixtureAttacks();
            foreach (var fighter in new[] { one, two })
            {
                var serialized = new SerializedObject(fighter);
                serialized.FindProperty("startingDurability").intValue = 1;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            var plan = Plan(one, two);
            var entry = Entry(plan, one, two);
            var result = runner.Run(plan, entry, Settings(entry, one, two, catalog.Catalog), Policy(), maximumTicks: 5000);
            Assert.That(result.Status, Is.EqualTo(AnalyticsBatchMatchStatus.Completed),
                $"Ticks={result.TickCount}, host={result.LastHostOutcome}, automatic={result.LastAutomaticOutcome}, " +
                $"command={result.LastCommandOutcome}, failure={result.FailureType}, cleanup={result.CleanupFailureType}");
            AssertClosed(runner, result);
            Assert.That(result.Success, Is.True);
            Assert.That(result.FinalMatchStatus, Is.EqualTo(MatchStatus.Completed));
            Assert.That(result.Capture.FinalizedMatch.CompletedRecord, Is.Not.Null);
            Assert.That(result.Capture.FinalizedMatch.WinnerPlayerIndex, Is.EqualTo(0).Or.EqualTo(1));
            Assert.That(result.Capture.EventTally.GetCount(GameplayEventType.MatchCompleted), Is.EqualTo(1));
            Assert.That(result.Capture.EventTally.GetCount(GameplayEventType.MatchAborted), Is.Zero);
            Assert.That(result.Capture.StartInfo.PlayerOneStartingDurability, Is.EqualTo(1));
            Assert.That(result.Capture.StartInfo.PlayerTwoStartingDurability, Is.EqualTo(1));
        }
        finally
        {
            if (runner.TryCleanup())
            {
                UnityEngine.Object.DestroyImmediate(two);
                UnityEngine.Object.DestroyImmediate(one);
            }
        }
    }

    [TestCase("seed")]
    [TestCase("difficulty")]
    [TestCase("input")]
    [TestCase("duration")]
    [TestCase("catalog")]
    [TestCase("fighters")]
    [TestCase("foreign")]
    [TestCase("mode")]
    public void BatchRunner_RejectsSettingsWhichWouldConfoundTheExperiment(string problem)
    {
        using var catalog = new EffectCatalogTestFixture();
        var one = LoadFighter("Abraxas"); var two = LoadFighter("Bones");
        var plan = Plan(one, two); var entry = Entry(plan, one, two);
        var settings = Settings(entry, one, two, catalog.Catalog);
        switch (problem)
        {
            case "seed": settings = Settings(entry, one, two, catalog.Catalog, seed: entry.Seed + 1); break;
            case "difficulty": settings = Settings(entry, one, two, catalog.Catalog, difficulty: AIDifficulty.Hard); break;
            case "input": settings = Settings(entry, one, two, catalog.Catalog, input: MatchInputScheme.Gamepad); break;
            case "duration": settings = Settings(entry, one, two, catalog.Catalog, duration: 1f); break;
            case "catalog": settings = Settings(entry, one, two, null); break;
            case "fighters": settings = Settings(entry, two, one, catalog.Catalog); break;
            case "foreign": entry = Entry(Plan(one, two), one, two); break;
            case "mode": settings = new MatchSettings(MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, entry.Seed, Database, one, two,
                effectDefinitionCatalog: catalog.Catalog); break;
        }
        var runner = new AnalyticsBatchMatchRunner();
        var result = runner.Run(plan, entry, settings, Policy());
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchMatchStatus.InvalidConfiguration));
        Assert.That(result.TickCount, Is.Zero);
        Assert.That(result.Capture, Is.Null);
        Assert.That(runner.HasPendingCleanup, Is.False);
    }

    [TestCase(0, 1)]
    [TestCase(-1, 1)]
    [TestCase(100001, 1)]
    [TestCase(1, 0)]
    [TestCase(1, 100001)]
    public void BatchRunner_BoundsAreValidatedBeforeCreatingMatch(int maximum, int stall)
    {
        using var catalog = new EffectCatalogTestFixture();
        var one = LoadFighter("Abraxas"); var two = LoadFighter("Bones");
        var plan = Plan(one, two); var entry = Entry(plan, one, two);
        var runner = new AnalyticsBatchMatchRunner();
        var result = runner.Run(plan, entry, Settings(entry, one, two, catalog.Catalog), Policy(), maximum, stall);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchMatchStatus.InvalidConfiguration));
        Assert.That(result.Capture, Is.Null);
        Assert.That(runner.HasPendingCleanup, Is.False);
    }

    [Test]
    public void BatchRunner_DisabledCollectionAndPreCancelledRunDoNotCreateMatch()
    {
        using var catalog = new EffectCatalogTestFixture();
        var one = LoadFighter("Abraxas"); var two = LoadFighter("Bones");
        var plan = Plan(one, two); var entry = Entry(plan, one, two);
        var runner = new AnalyticsBatchMatchRunner();
        var settings = Settings(entry, one, two, catalog.Catalog);
        Assert.That(AnalyticsBatchMatchRunner.IsDevelopmentAvailable, Is.True);
        var disabled = runner.Run(plan, entry, settings, new AnalyticsSettings());
        Assert.That(disabled.Status, Is.EqualTo(AnalyticsBatchMatchStatus.CollectionDisabled));
        Assert.That(disabled.Capture, Is.Null);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var cancelled = runner.Run(plan, entry, settings, Policy(), cancellationToken: cancellation.Token);
        Assert.That(cancelled.Status, Is.EqualTo(AnalyticsBatchMatchStatus.Cancelled));
        Assert.That(cancelled.Capture, Is.Null);
        Assert.That(cancelled.TickCount, Is.Zero);
        Assert.That(runner.HasPendingCleanup, Is.False);
        Assert.That(runner.TryCleanup(), Is.True);
    }

    [Test]
    public void BatchRunner_CannotReuseExecutedRunnerOrOverwriteItsResult()
    {
        using var catalog = new EffectCatalogTestFixture();
        var one = LoadFighter("Abraxas"); var two = LoadFighter("Bones");
        var plan = Plan(one, two); var entry = Entry(plan, one, two);
        var settings = Settings(entry, one, two, catalog.Catalog);
        var runner = new AnalyticsBatchMatchRunner();
        var first = runner.Run(plan, entry, settings, Policy(), maximumTicks: 1);
        AssertClosed(runner, first);
        var second = runner.Run(plan, entry, settings, Policy(), maximumTicks: 1);
        Assert.That(second.Status, Is.EqualTo(AnalyticsBatchMatchStatus.AlreadyRun));
        Assert.That(second.Capture, Is.Null);
        Assert.That(runner.LastResult, Is.SameAs(first));
    }

    [Test]
    public void BatchRunner_ObserverCannotStartOrCleanupCrossMatchRunner()
    {
        var c = CreateMatch();
        var runner = new AnalyticsBatchMatchRunner();
        AnalyticsBatchMatchResult result = null;
        bool? cleaned = null;
        var callback = new Callback(e =>
        {
            if (e.EventType != GameplayEventType.MatchStarted) return;
            result = runner.Run(null, null, null, Policy());
            cleaned = runner.TryCleanup();
        });
        Assert.That(c.RegisterGameplayObserver(callback), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchMatchStatus.DeferredDuringGameplayPublication));
        Assert.That(cleaned, Is.False);
        Assert.That(runner.HasPendingCleanup, Is.False);
        Assert.That(c.AbortMatch().Success, Is.True);
    }
}
