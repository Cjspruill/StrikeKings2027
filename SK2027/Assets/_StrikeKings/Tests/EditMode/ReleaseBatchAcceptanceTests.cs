using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;

public sealed class ReleaseBatchAcceptanceTests
{
    private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";
    private const string First = "fighter_abraxas";
    private const string Second = "fighter_bones";

    private static ReleaseMatchContent Content()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
        Assert.That(content, Is.Not.Null);
        return content;
    }

    private static AnalyticsSettings Policy()
        => new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: false);

    private static AnalyticsBatchPlan FullPlan(ReleaseMatchContent content)
        => ReleaseBatchFactory.CreatePlan(content, new[] { AIDifficulty.Easy, AIDifficulty.Medium, AIDifficulty.Hard },
            1, 2027, "2027-test", "1.1", "1.1.0");

    private static AnalyticsBatchPlan SmallPlan(string fighter = First)
        => AnalyticsBatchPlan.Create(new[] { fighter }, new[] { AIDifficulty.Easy },
            1, 2027, "2027-test", "1.1", "1.1.0");

    [Test]
    public void FullPlan_BindsAll384PlannedFixturesToRealReleaseAssets()
    {
        var content = Content();
        var plan = FullPlan(content);
        Assert.That(plan.FighterIds, Is.EquivalentTo(content.Fighters.Select(f => f.FighterId)));
        Assert.That(plan.MatchCount, Is.EqualTo(384));
        Assert.That(plan.UnorderedPairCount, Is.EqualTo(36));
        // Reversed non-mirror legs deliberately share a seed to control
        // randomness across seat swaps. Mirror fixtures need only one leg.
        var seedGroups = plan.Matches.GroupBy(m => m.Seed).ToArray();
        Assert.That(seedGroups.Length, Is.EqualTo(216));
        Assert.That(seedGroups.Count(g => g.Count() == 1), Is.EqualTo(48));
        Assert.That(seedGroups.Count(g => g.Count() == 2), Is.EqualTo(168));
        foreach (var group in seedGroups)
        {
            var first = group.Single(m => !m.IsSeatReversed);
            if (group.Count() == 1)
            {
                Assert.That(first.PlayerOneFighterId, Is.EqualTo(first.PlayerTwoFighterId));
                continue;
            }
            var reversed = group.Single(m => m.IsSeatReversed);
            Assert.That(reversed.PlayerOneFighterId, Is.EqualTo(first.PlayerTwoFighterId));
            Assert.That(reversed.PlayerTwoFighterId, Is.EqualTo(first.PlayerOneFighterId));
            Assert.That(reversed.PairIndex, Is.EqualTo(first.PairIndex));
            Assert.That(reversed.Difficulty, Is.EqualTo(first.Difficulty));
            Assert.That(reversed.OpeningPlayerIndex, Is.EqualTo(first.OpeningPlayerIndex));
            Assert.That(reversed.RepetitionIndex, Is.EqualTo(first.RepetitionIndex));
        }
        var byId = content.Fighters.ToDictionary(f => f.FighterId);
        foreach (var match in plan.Matches)
        {
            var settings = ReleaseBatchFactory.CreateSettings(content, match);
            Assert.That(settings.CardDatabase, Is.SameAs(content.CardDatabase));
            Assert.That(settings.EffectDefinitionCatalog, Is.SameAs(content.EffectCatalog));
            Assert.That(settings.PlayerOneFighter, Is.SameAs(byId[match.PlayerOneFighterId]));
            Assert.That(settings.PlayerTwoFighter, Is.SameAs(byId[match.PlayerTwoFighterId]));
            Assert.That(settings.Seed, Is.EqualTo(match.Seed));
            Assert.That(settings.Difficulty, Is.EqualTo(match.Difficulty));
            Assert.That(settings.Mode, Is.EqualTo(MatchMode.PlayerVsAI));
            Assert.That(settings.InputScheme, Is.EqualTo(MatchInputScheme.KeyboardMouse));
            Assert.That(settings.ReactionClaimDurationSeconds, Is.EqualTo(MatchSettings.DefaultReactionClaimDurationSeconds));
        }
    }

    private static AnalyticsBatchMatchResult Run(ReleaseMatchContent content,
        AnalyticsBatchPlan plan, AnalyticsBatchMatchPlan match)
    {
        var runner = new AnalyticsBatchMatchRunner();
        try
        {
            var result = runner.Run(plan, match, ReleaseBatchFactory.CreateSettings(content, match), Policy());
            Assert.That(result.Success, Is.True,
                $"Seed {match.Seed}; {match.PlayerOneFighterId} vs {match.PlayerTwoFighterId}; {match.Difficulty}; " +
                $"status={result.Status}; ticks={result.TickCount}; host={result.LastHostOutcome}; " +
                $"automatic={result.LastAutomaticOutcome}; command={result.LastCommandOutcome}; " +
                $"failure={result.FailureType}; cleanup={result.CleanupFailureType}");
            Assert.That(runner.HasPendingCleanup, Is.False);
            Assert.That(result.FinalMatchStatus, Is.EqualTo(MatchStatus.Completed));
            Assert.That(result.AICommandCount, Is.GreaterThan(0));
            Assert.That(result.TickCount, Is.GreaterThan(0));
            Assert.That(result.TickCount, Is.LessThanOrEqualTo(AnalyticsBatchMatchRunner.DefaultMaximumTicks));
            var capture = result.Capture;
            Assert.That(capture, Is.Not.Null);
            Assert.That(capture.Reason, Is.EqualTo(AnalyticsCaptureCloseReason.Completed));
            Assert.That(capture.IsPartial, Is.False);
            Assert.That(capture.HasProcessingFault, Is.False);
            Assert.That(capture.HasTerminalEvent, Is.True);
            Assert.That(capture.LastFullyProcessedSequence, Is.EqualTo(capture.LastSequenceNumber));
            Assert.That(capture.EventTally.GetCount(GameplayEventType.MatchCompleted), Is.EqualTo(1));
            Assert.That(capture.EventTally.GetCount(GameplayEventType.MatchAborted), Is.Zero);
            Assert.That(plan.MatchesStartup(match, capture.StartInfo, capture.Metadata), Is.True);
            Assert.That(capture.StartInfo.CardDatabaseRevision, Is.EqualTo(content.CardDatabase.DataRevision));
            Assert.That(AnalyticsContentFingerprint.IsValid(capture.StartInfo.ContentFingerprint), Is.True);
            var final = capture.FinalizedMatch;
            Assert.That(final.CompletedRecord, Is.Not.Null);
            Assert.That(final.TotalTurns, Is.GreaterThan(0));
            Assert.That(final.TotalRounds, Is.GreaterThan(0));
            Assert.That(final.WinnerPlayerIndex, Is.EqualTo(0).Or.EqualTo(1));
            return result;
        }
        finally
        {
            if (runner.HasPendingCleanup)
                Assert.That(runner.TryCleanup(), Is.True, "Development runner retained a live match after recovery.");
        }
    }

    [TestCase("fighter_abraxas", "fighter_bones", AIDifficulty.Easy, 0)]
    [TestCase("fighter_creature", "fighter_cyrus", AIDifficulty.Easy, 1)]
    [TestCase("fighter_gigatross", "fighter_greg", AIDifficulty.Medium, 0)]
    [TestCase("fighter_neteru", "fighter_titan", AIDifficulty.Medium, 1)]
    [TestCase("fighter_bones", "fighter_abraxas", AIDifficulty.Hard, 1)]
    [TestCase("fighter_titan", "fighter_titan", AIDifficulty.Hard, 0)]
    public void ReleaseCatalog_AIvsAICompletesAuthoritativeMatch(
        string first, string second, AIDifficulty difficulty, int opener)
    {
        var content = Content();
        var plan = FullPlan(content);
        var match = plan.Matches.Single(m => m.PlayerOneFighterId == first &&
            m.PlayerTwoFighterId == second && m.Difficulty == difficulty && m.OpeningPlayerIndex == opener);
        Run(content, plan, match);
    }

    [Test]
    public void SameFixture_RepeatsOutcomeAndEventCountsWithNewMatchIdentity()
    {
        var content = Content();
        var plan = FullPlan(content);
        var match = plan.Matches.Single(m => m.PlayerOneFighterId == First &&
            m.PlayerTwoFighterId == Second && m.Difficulty == AIDifficulty.Easy && m.OpeningPlayerIndex == 0);
        var a = Run(content, plan, match);
        var b = Run(content, plan, match);
        Assert.That(a.Capture.MatchId, Is.Not.EqualTo(b.Capture.MatchId));
        Assert.That(a.TickCount, Is.EqualTo(b.TickCount));
        Assert.That(a.AICommandCount, Is.EqualTo(b.AICommandCount));
        Assert.That(a.Capture.LastSequenceNumber, Is.EqualTo(b.Capture.LastSequenceNumber));
        Assert.That(a.Capture.FinalizedMatch.WinnerPlayerIndex, Is.EqualTo(b.Capture.FinalizedMatch.WinnerPlayerIndex));
        Assert.That(a.Capture.FinalizedMatch.VictoryReason, Is.EqualTo(b.Capture.FinalizedMatch.VictoryReason));
        Assert.That(a.Capture.FinalizedMatch.TotalTurns, Is.EqualTo(b.Capture.FinalizedMatch.TotalTurns));
        foreach (GameplayEventType type in Enum.GetValues(typeof(GameplayEventType)))
            Assert.That(a.Capture.EventTally.GetCount(type), Is.EqualTo(b.Capture.EventTally.GetCount(type)), type.ToString());
    }

    [Test]
    public void Coordinator_UnknownFighterRejectedBeforeRunning()
    {
        Assert.Throws<ArgumentException>(() => ReleaseBatchFactory.CreateCoordinator(Content(),
            SmallPlan("fighter_unapproved"), Policy()));
    }

    [Test]
    public void Coordinator_CancellationBeforeAdvanceDoesNotStartAnyMatch()
    {
        var coordinator = ReleaseBatchFactory.CreateCoordinator(Content(), SmallPlan(), Policy());
        Assert.That(coordinator.LastSnapshot.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Ready));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var result = coordinator.Advance(1, cancellation.Token);
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.Cancelled));
        Assert.That(result.AttemptedCount, Is.Zero);
        Assert.That(result.AcceptedCaptureCount, Is.Zero);
    }

    [Test]
    public void Coordinator_BoundedStopDoesNotInventCompletedRecord()
    {
        var coordinator = ReleaseBatchFactory.CreateCoordinator(Content(), SmallPlan(), Policy(), maximumTicks: 1);
        var result = coordinator.Advance();
        if (result.Status == AnalyticsBatchExecutionStatus.CleanupPending)
            result = coordinator.RetryCleanup();
        Assert.That(result.Status, Is.EqualTo(AnalyticsBatchExecutionStatus.StoppedOnFailure));
        Assert.That(result.AttemptedCount, Is.EqualTo(1));
        Assert.That(result.SuccessfulCount, Is.Zero);
        Assert.That(result.CompletedCaptureCount, Is.Zero);
        var row = result.Entries.Single();
        Assert.That(row.RunResult.Status, Is.EqualTo(AnalyticsBatchMatchStatus.TickLimitReached));
        Assert.That(row.RunResult.CleanupPending, Is.False);
        Assert.That(row.AcceptedCapture, Is.Not.Null);
        Assert.That(row.AcceptedCapture.Reason, Is.EqualTo(AnalyticsCaptureCloseReason.Aborted));
        Assert.That(row.AcceptedCapture.FinalizedMatch.CompletedRecord, Is.Null);
        Assert.That(result.NotAttemptedCount, Is.EqualTo(1));
    }
}
