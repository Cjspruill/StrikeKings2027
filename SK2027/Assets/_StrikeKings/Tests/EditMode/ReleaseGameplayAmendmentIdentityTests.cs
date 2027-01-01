using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;
using UnityEngine;

public sealed class ReleaseGameplayAmendmentIdentityTests
{
    private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";

    private static ReleaseMatchContent Content()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
        Assert.That(content, Is.Not.Null);
        return content;
    }

    [Test]
    public void LiveCapture_UsesAmendedRulesIdentityAndEnrollsClock()
    {
        var go = new GameObject("Amended release host test");
        var host = go.AddComponent<ReleaseMatchSceneHost>();
        try
        {
            Assert.That(host.TryStartMatch(Content(), new ReleaseSceneLaunchOptions(
                MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse,
                AIDifficulty.Easy, 123, "fighter_abraxas", "fighter_bones"),
                captureAnalytics: true), Is.True, host.LastError);
            Assert.That(host.OwnedSession.StartInfo.RulesVersion, Is.EqualTo("1.2"));
            Assert.That(host.OwnedSession.Metadata.RulesVersion, Is.EqualTo("1.2"));
            Assert.That(host.OwnedSession.StartInfo.ContentRevision, Is.EqualTo("1.1.0"));
            Assert.That(host.CurrentTurnClock, Is.Null);
            Assert.That(host.AdvanceFrame(0d), Is.True, host.LastError);
            Assert.That(host.CurrentTurnClock.HasValue, Is.True);
        }
        finally
        {
            host.TryStopMatch();
            Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void DefaultBalancePlan_UsesAmendedRulesIdentityWithoutRelabelingExplicitPlans()
    {
        var content = Content();
        var profiles = new[] { AIDifficulty.Easy };
        var current = ReleaseBatchFactory.CreateCurrentPlan(content, profiles, 1, 2027, "test");
        var historical = ReleaseBatchFactory.CreatePlan(content, profiles, 1, 2027, "test", "1.1", "1.1.0");
        Assert.That(current.RulesVersion, Is.EqualTo("1.2"));
        Assert.That(current.ContentRevision, Is.EqualTo("1.1.0"));
        Assert.That(historical.RulesVersion, Is.EqualTo("1.1"));
        Assert.That(current.MatchCount, Is.EqualTo(historical.MatchCount));
        Assert.That(current.Matches[0].Seed, Is.EqualTo(historical.Matches[0].Seed));

        var runner = new AnalyticsBatchMatchRunner();
        try
        {
            var match = current.Matches[0];
            var result = runner.Run(current, match, ReleaseBatchFactory.CreateSettings(content, match),
                new AnalyticsSettings(collectionEnabled: true));
            Assert.That(result.Success, Is.True, result.Status.ToString());
            Assert.That(result.Capture.StartInfo.RulesVersion, Is.EqualTo("1.2"));
            Assert.That(result.Capture.Metadata.IsAutomatedPlaytest, Is.True);
            Assert.That(result.Capture.Metadata.RulesVersion, Is.EqualTo("1.2"));
            Assert.That(result.Capture.HasProcessingFault, Is.False);
            Assert.That(result.Capture.EventTally.GetCount(GameplayEventType.MatchCompleted), Is.EqualTo(1));
        }
        finally
        {
            if (runner.HasPendingCleanup)
                Assert.That(runner.TryCleanup(), Is.True);
        }
    }

    [Test]
    public void DevelopmentHost_DoesNotEnrollLiveTurnClock()
    {
        var content = Content();
        var plan = ReleaseBatchFactory.CreateCurrentPlan(content, new[] { AIDifficulty.Easy }, 1, 2027, "test");
        using var controller = MatchController.CreateDevelopmentBatch(
            ReleaseBatchFactory.CreateSettings(content, plan.Matches[0]));
        Assert.That(controller.InitializeMatch().Success, Is.True);
        var host = MatchDecisionHost.CreateDevelopmentBatch(controller);
        Assert.That(host.IsDevelopmentBatch, Is.True);
        Assert.That(controller.ParticipantCommands.TurnClock, Is.Null);
        Assert.That(controller.AbortMatch().Success, Is.True);
    }
}
