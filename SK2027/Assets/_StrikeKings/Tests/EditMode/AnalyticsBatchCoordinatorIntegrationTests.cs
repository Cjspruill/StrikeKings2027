using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using UnityEditor;

public class AnalyticsBatchCoordinatorIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsSettings Policy(bool enabled = true) => new AnalyticsSettings(collectionEnabled: enabled);
    private static AnalyticsBatchPlan Plan(params FighterData[] fighters) => AnalyticsBatchPlan.Create(
        fighters.Select(f => f.FighterId), new[] { AIDifficulty.Easy }, 1, 123, "batch-game", "batch-rules");

    private MatchSettings Settings(AnalyticsBatchMatchPlan match, FighterData one, FighterData two,
        EffectDefinitionCatalog catalog) => new MatchSettings(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse,
        match.Difficulty, match.Seed, Database, one, two, MatchSettings.DefaultReactionClaimDurationSeconds, catalog);

    private sealed class Execution : IAnalyticsBatchMatchExecution
    {
        public Func<AnalyticsBatchMatchPlan, AnalyticsBatchMatchResult> OnRun;
        public Func<bool> OnCleanup;
        public bool HasPendingCleanup { get; set; }
        public AnalyticsBatchMatchResult LastResult { get; set; }
        public AnalyticsBatchMatchResult Run(AnalyticsBatchPlan plan, AnalyticsBatchMatchPlan match,
            MatchSettings settings, AnalyticsSettings policy, int ticks, int stall, CancellationToken token)
            => LastResult = OnRun(match);
        public bool TryCleanup() => OnCleanup == null || OnCleanup();
    }

    private sealed class Callback : IGameplayEventObserver
    {
        internal Action<GameplayEvent> Action;
        public void OnGameplayEvent(GameplayEvent entry) => Action(entry);
    }

    private AnalyticsBatchCoordinator Fake(AnalyticsBatchPlan plan, FighterData fighter, EffectDefinitionCatalog catalog,
        Func<IAnalyticsBatchMatchExecution> runner, bool continuation = true)
        => new AnalyticsBatchCoordinator(plan, match => Settings(match, fighter, fighter, catalog),
            Policy(), continuation, 1, 128, runner);

    [Test]
    public void BatchCoordinator_ActualMatchesAreOrderedAndCapturesAreIndependent()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Abraxas");
        var plan = Plan(fighter);
        var calls = new List<int>();
        var batch = new AnalyticsBatchCoordinator(plan, match =>
        {
            calls.Add(match.MatchIndex);
            return Settings(match, fighter, fighter, catalog.Catalog);
        }, Policy(), continueOnFailure: true, maximumTicks: 1);
        var initial = batch.LastSnapshot;
        var first = batch.Advance();
        Assert.That(first.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Paused));
        Assert.That(first.AttemptedCount, Is.EqualTo(1));
        Assert.That(first.Entries[0].RunResult.Status, Is.EqualTo(AnalyticsBatchMatchStatus.TickLimitReached));
        var last = batch.Advance(16);
        Assert.That(last.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Completed));
        Assert.That(calls, Is.EqualTo(new[] { 0, 1 }));
        Assert.That(last.AllSucceeded, Is.False);
        Assert.That(last.FailedCount, Is.EqualTo(2));
        Assert.That(last.AcceptedCaptureCount, Is.EqualTo(2));
        Assert.That(last.AbortedCaptureCount, Is.EqualTo(2));
        Assert.That(last.CompletedCaptureCount, Is.Zero);
        Assert.That(last.NotAttemptedCount, Is.Zero);
        Assert.That(last.TotalTicks, Is.EqualTo(2));
        Assert.That(last.Entries.Select(e => e.AcceptedCapture.MatchId).Distinct().Count(), Is.EqualTo(2));
        foreach (var row in last.Entries)
        {
            Assert.That(row.AcceptedCapture.FinalizedMatch.IsAborted, Is.True);
            Assert.That(row.AcceptedCapture.FinalizedMatch.WinnerPlayerIndex, Is.Null);
            Assert.That(plan.MatchesStartup(row.Match, row.AcceptedCapture.StartInfo, row.AcceptedCapture.Metadata), Is.True);
        }
        Assert.That(initial.AttemptedCount, Is.Zero);
        Assert.That(first.AttemptedCount, Is.EqualTo(1));
        Assert.That(first.BatchId, Is.EqualTo(last.BatchId));
        Assert.That(batch.Advance(), Is.SameAs(last));
        Assert.That(batch.RetryCleanup(), Is.SameAs(last));
    }

    [Test]
    public void BatchCoordinator_ActualDefaultStopsAfterFirstFailure()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Bones"); var plan = Plan(fighter);
        int calls = 0;
        var batch = new AnalyticsBatchCoordinator(plan, match =>
        {
            calls++;
            return Settings(match, fighter, fighter, catalog.Catalog);
        }, Policy(), maximumTicks: 1);
        var result = batch.Advance(16);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.StoppedOnFailure));
        Assert.That(result.NotAttemptedCount, Is.EqualTo(1));
        Assert.That(result.AbortedCaptureCount, Is.EqualTo(1));
        Assert.That(batch.Advance(), Is.SameAs(result));
        Assert.That(calls, Is.EqualTo(1));
    }

    [Test]
    public void BatchCoordinator_ActualVictoryUsesAuthoritativeOutcomes()
    {
        using var catalog = new EffectCatalogTestFixture();
        var one = UnityEngine.Object.Instantiate(LoadFighter("Abraxas"));
        var two = UnityEngine.Object.Instantiate(LoadFighter("Bones"));
        try
        {
            foreach (var fighter in new[] { one, two })
            {
                var serialized = new SerializedObject(fighter);
                serialized.FindProperty("startingDurability").intValue = 1;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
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
            var plan = Plan(one, two);
            FighterData Fighter(string id) => id == one.FighterId ? one : two;
            var batch = new AnalyticsBatchCoordinator(plan, match =>
                Settings(match, Fighter(match.PlayerOneFighterId), Fighter(match.PlayerTwoFighterId), catalog.Catalog),
                Policy(), maximumTicks: 5000);
            var result = batch.Advance(16);
            Assert.That(result.AllSucceeded, Is.True, string.Join(", ", result.Entries.Select(e =>
                e.Match.MatchIndex + ":" + e.Status + ":" + e.RunResult?.Status + ":" + e.RunResult?.LastHostOutcome)));
            Assert.That(result.SuccessfulCount, Is.EqualTo(plan.MatchCount));
            Assert.That(result.CompletedCaptureCount, Is.EqualTo(plan.MatchCount));
            Assert.That(result.Entries.All(e => e.AcceptedCapture.FinalizedMatch.IsCompleted), Is.True);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(one);
            UnityEngine.Object.DestroyImmediate(two);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BatchCoordinator_SettingsFailurePolicy(bool continuation)
    {
        var plan = Plan(LoadFighter("Bones"));
        int calls = 0;
        var batch = new AnalyticsBatchCoordinator(plan, match =>
        {
            calls++;
            if (match.MatchIndex == 0) throw new InvalidOperationException("not retained");
            return null;
        }, Policy(), continuation);
        var result = batch.Advance(16);
        Assert.That(result.Entries[0].Status, Is.EqualTo(AnalyticsBatchEntryStatus.SettingsFactoryFailed));
        Assert.That(result.Entries[0].FailureType, Is.EqualTo("InvalidOperationException"));
        Assert.That(result.Status, Is.EqualTo(continuation ? AnalyticsBatchExecutionStatus.Completed :
            AnalyticsBatchExecutionStatus.StoppedOnFailure));
        Assert.That(calls, Is.EqualTo(continuation ? 2 : 1));
        if (continuation) Assert.That(result.Entries[1].Status, Is.EqualTo(AnalyticsBatchEntryStatus.SettingsUnavailable));
        Assert.That(result.AcceptedCaptureCount, Is.Zero);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(17)]
    public void BatchCoordinator_RejectsInvalidChunkWithoutMutation(int count)
    {
        var batch = new AnalyticsBatchCoordinator(Plan(LoadFighter("Bones")), _ => throw new Exception(), Policy());
        var initial = batch.LastSnapshot;
        Assert.That(batch.Advance(count).Status, Is.EqualTo(AnalyticsBatchExecutionStatus.InvalidChunkSize));
        Assert.That(batch.LastSnapshot, Is.SameAs(initial));
    }

    [Test]
    public void BatchCoordinator_DisabledCollectionDoesNotInvokeFactory()
    {
        int calls = 0;
        var batch = new AnalyticsBatchCoordinator(Plan(LoadFighter("Bones")), _ => { calls++; return null; }, Policy(false));
        var initial = batch.LastSnapshot;
        Assert.That(batch.Advance().Status, Is.EqualTo(AnalyticsBatchExecutionStatus.CollectionDisabled));
        Assert.That(batch.LastSnapshot, Is.SameAs(initial));
        Assert.That(calls, Is.Zero);
    }

    [Test]
    public void BatchCoordinator_PreCancelledDoesNotAttemptMatch()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        int calls = 0;
        var batch = new AnalyticsBatchCoordinator(Plan(LoadFighter("Bones")), _ => { calls++; return null; }, Policy());
        var result = batch.Advance(16, cancellation.Token);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Cancelled));
        Assert.That(result.AttemptedCount, Is.Zero);
        Assert.That(calls, Is.Zero);
        Assert.That(batch.Advance(), Is.SameAs(result));
    }

    [Test]
    public void BatchCoordinator_CancellationDuringSettingsStopsActualRunner()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var cancellation = new CancellationTokenSource();
        var fighter = LoadFighter("Bones");
        var batch = new AnalyticsBatchCoordinator(Plan(fighter), match =>
        {
            cancellation.Cancel();
            return Settings(match, fighter, fighter, catalog.Catalog);
        }, Policy(), continueOnFailure: true);
        var result = batch.Advance(16, cancellation.Token);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Cancelled));
        Assert.That(result.AttemptedCount, Is.EqualTo(1));
        Assert.That(result.Entries[0].RunResult.Status, Is.EqualTo(AnalyticsBatchMatchStatus.Cancelled));
        Assert.That(result.AcceptedCaptureCount, Is.Zero);
    }

    [Test]
    public void BatchCoordinator_ReentrantFactoryCannotAdvanceOrCleanup()
    {
        AnalyticsBatchCoordinator batch = null;
        AnalyticsBatchExecutionSnapshot insideAdvance = null, insideCleanup = null;
        batch = new AnalyticsBatchCoordinator(Plan(LoadFighter("Bones")), _ =>
        {
            insideAdvance = batch.Advance();
            insideCleanup = batch.RetryCleanup();
            return null;
        }, Policy());
        var result = batch.Advance();
        Assert.That(insideAdvance.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Busy));
        Assert.That(insideCleanup.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Busy));
        Assert.That(result.AttemptedCount, Is.EqualTo(1));
    }

    [Test]
    public void BatchCoordinator_ObserverCannotAdvanceOrCleanup()
    {
        var controller = CreateMatch();
        var batch = new AnalyticsBatchCoordinator(Plan(LoadFighter("Bones")), _ => throw new Exception(), Policy());
        AnalyticsBatchExecutionSnapshot advance = null, cleanup = null;
        var callback = new Callback { Action = e =>
        {
            if (e.EventType != GameplayEventType.MatchStarted) return;
            advance = batch.Advance();
            cleanup = batch.RetryCleanup();
        }};
        Assert.That(controller.RegisterGameplayObserver(callback), Is.True);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        Assert.That(advance.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.DeferredDuringGameplayPublication));
        Assert.That(cleanup.Status, Is.EqualTo(advance.Status));
        Assert.That(batch.LastSnapshot.AttemptedCount, Is.Zero);
        Assert.That(controller.AbortMatch().Success, Is.True);
    }

    [Test]
    public void BatchCoordinator_WrongThreadCannotRunOrCleanup()
    {
        var batch = new AnalyticsBatchCoordinator(Plan(LoadFighter("Bones")), _ => throw new Exception(), Policy());
        AnalyticsBatchExecutionSnapshot advance = null, cleanup = null;
        var thread = new Thread(() => { advance = batch.Advance(); cleanup = batch.RetryCleanup(); });
        thread.Start();
        Assert.That(thread.Join(5000), Is.True);
        Assert.That(advance.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.WrongThread));
        Assert.That(cleanup.Status, Is.EqualTo(advance.Status));
        Assert.That(batch.LastSnapshot.AttemptedCount, Is.Zero);
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void BatchCoordinator_PendingCleanupOwnsSlotUntilExplicitRetry(bool continuation, bool cancel)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var source = new CancellationTokenSource();
        var fighter = LoadFighter("Bones"); var plan = Plan(fighter);
        int created = 0, cleanupCalls = 0;
        var execution = new Execution { HasPendingCleanup = true };
        execution.OnRun = match => new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.TickLimitReached,
            match, ticks: 1, cleanupPending: true);
        execution.OnCleanup = () =>
        {
            if (++cleanupCalls == 1) return false;
            execution.HasPendingCleanup = false;
            execution.LastResult = new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.TickLimitReached,
                plan.Matches[0], ticks: 1, recovery: 2);
            return true;
        };
        var batch = Fake(plan, fighter, catalog.Catalog, () =>
        {
            if (++created == 1) return execution;
            return new Execution { OnRun = m => new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.TickLimitReached, m) };
        }, continuation);
        var pending = batch.Advance(16);
        Assert.That(pending.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.CleanupPending));
        Assert.That(pending.PendingCount, Is.EqualTo(1));
        Assert.That(pending.FailedCount, Is.Zero);
        Assert.That(pending.AcceptedCaptureCount, Is.Zero);
        if (cancel) source.Cancel();
        Assert.That(batch.Advance(16, source.Token), Is.SameAs(pending));
        Assert.That(batch.RetryCleanup().PendingCount, Is.EqualTo(1));
        var clean = batch.RetryCleanup();
        Assert.That(clean.Status, Is.EqualTo(cancel ? AnalyticsBatchExecutionStatus.Cancelled :
            continuation ? AnalyticsBatchExecutionStatus.Paused : AnalyticsBatchExecutionStatus.StoppedOnFailure));
        Assert.That(clean.AttemptedCount, Is.EqualTo(1));
        Assert.That(clean.FailedCount, Is.EqualTo(1));
        Assert.That(clean.TotalRecoveryTicks, Is.EqualTo(2));
        Assert.That(pending.PendingCount, Is.EqualTo(1));
        Assert.That(created, Is.EqualTo(1));
        var next = batch.Advance(16);
        Assert.That(created, Is.EqualTo(continuation && !cancel ? 2 : 1));
        Assert.That(next.PendingCount, Is.Zero);
    }

    [Test]
    public void BatchCoordinator_RejectsSuccessWithoutAuthoritativeCapture()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Bones"); var plan = Plan(fighter);
        var batch = Fake(plan, fighter, catalog.Catalog, () => new Execution
        {
            OnRun = match => new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.Completed, match)
        });
        var result = batch.Advance(16);
        Assert.That(result.AllSucceeded, Is.False);
        Assert.That(result.Entries.All(e => e.Status == AnalyticsBatchEntryStatus.InvalidResult), Is.True);
    }

    [Test]
    public void BatchCoordinator_RejectsDuplicateCaptureEvenForSharedSeed()
    {
        using var catalog = new EffectCatalogTestFixture();
        var one = LoadFighter("Abraxas"); var two = LoadFighter("Bones"); var plan = Plan(one, two);
        var pair = plan.Matches.GroupBy(m => m.Seed).First(g => g.Count() > 1).Select(m => m.MatchIndex).ToArray();
        Guid id = Guid.NewGuid();
        var batch = Fake(plan, one, catalog.Catalog, () => new Execution
        {
            OnRun = match =>
            {
                AnalyticsCaptureClosure capture = null;
                if (pair.Contains(match.MatchIndex))
                    capture = new AnalyticsCaptureClosure(id, match.Seed, AnalyticsCaptureCloseReason.Detached,
                        0, 0, false, 0, 0, false, false, DateTimeOffset.UtcNow, null, null, null, null,
                        null, null, null, null, null, null, null);
                return new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.InitializationFailed, match, capture: capture);
            }
        });
        var result = batch.Advance(16);
        Assert.That(result.AcceptedCaptureCount, Is.EqualTo(1));
        Assert.That(result.PartialCaptureCount, Is.EqualTo(1));
        Assert.That(result.Entries.Count(e => e.Status == AnalyticsBatchEntryStatus.DuplicateCapture),
            Is.EqualTo(pair.Length - 1));
    }

    [Test]
    public void BatchCoordinator_RejectsMismatchedRunnerIndex()
    {
        using var catalog = new EffectCatalogTestFixture();
        var fighter = LoadFighter("Bones"); var plan = Plan(fighter);
        var batch = Fake(plan, fighter, catalog.Catalog, () => new Execution
        {
            OnRun = match => new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.TickLimitReached,
                plan.Matches[1 - match.MatchIndex])
        });
        Assert.That(batch.Advance(16).Entries.All(e => e.Status == AnalyticsBatchEntryStatus.InvalidResult), Is.True);
    }

    [Test]
    public void BatchCoordinator_SeparateSessionsHaveSeparateIdsAndLedgers()
    {
        var plan = Plan(LoadFighter("Bones"));
        var first = new AnalyticsBatchCoordinator(plan, _ => null, Policy());
        var second = new AnalyticsBatchCoordinator(plan, _ => null, Policy());
        var stopped = first.Advance();
        Assert.That(second.LastSnapshot.BatchId, Is.Not.EqualTo(stopped.BatchId));
        Assert.That(second.LastSnapshot.AttemptedCount, Is.Zero);
    }
}
