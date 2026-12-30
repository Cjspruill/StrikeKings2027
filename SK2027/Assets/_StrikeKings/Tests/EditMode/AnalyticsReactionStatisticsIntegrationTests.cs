using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsReactionStatisticsIntegrationTests : MatchFoundationIntegrationFixture
{
    [TestCase(MatchMode.LocalPlayerVsPlayer)]
    [TestCase(MatchMode.PlayerVsAI)]
    public void ReactionStatistics_InitializedOnlyAtCommittedStartup(MatchMode mode)
    {
        var c = CreateMatch("Abraxas", "Bones", mode);
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(r.HasInitializedReactionStatistics, Is.False);
        Assert.That(r.ReactionStatistics, Is.Null);
        Assert.That(r.ReactionObservations, Is.Null);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(r.HasInitializedReactionStatistics, Is.True);
        Assert.That(r.ReactionStatistics.Records.Count(), Is.EqualTo(2));
        Assert.That(r.ReactionStatistics.Records.Select(x => x.PlayerIndex), Is.EqualTo(new[] { 0, 1 }));
        foreach (var s in r.ReactionStatistics.Records)
        {
            Assert.That(s.WindowsOffered, Is.Zero);
            Assert.That(s.WindowsClaimed, Is.Zero);
            Assert.That(s.ReactionsSubmitted, Is.Zero);
            Assert.That(s.ReactionsResolved, Is.Zero);
            Assert.That(s.ClaimRate, Is.Zero);
            Assert.That(s.TimeoutRate, Is.Zero);
            Assert.That(s.ReactionResolutionRate, Is.Zero);
        }
        Assert.That(r.ReactionObservations.All(x => x.AverageClaimSeconds == null &&
            x.AverageSelectionSeconds == null), Is.True);
    }

    [Test]
    public void ReactionStatistics_DisabledCollectionNeverInitializes()
    {
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: false,
            localPersistenceEnabled: true, localExportEnabled: true));
        Assert.That(r.TryAttach(c), Is.False);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(r.ReactionStatistics, Is.Null);
        Assert.That(r.ReactionObservations, Is.Null);
    }

    [Test]
    public void ReactionStatistics_PrestartAbortDoesNotInventParticipants()
    {
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.Match.TryBeginInitialization(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.HasTerminalEvent, Is.True);
        Assert.That(r.ReactionStatistics, Is.Null);
    }

    [Test]
    public void ReactionStatistics_IdenticalSeedPreservesGameplayAndRandomStreams()
    {
        var c = CreateMatch(seed: 404);
        var control = CreateMatch(seed: 404);
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(control.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(control.ResolveBeginDraw(control.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(GetHandIds(c.ActivePlayer), Is.EqualTo(GetHandIds(control.ActivePlayer)));
        Assert.That(GetOrderedDeckIds(c.ActivePlayer), Is.EqualTo(GetOrderedDeckIds(control.ActivePlayer)));
        Assert.That(c.GameplayEventCount, Is.EqualTo(control.GameplayEventCount));
        for (int i = 0; i < 8; i++)
        {
            Assert.That(c.Randomness.NextGameplay(1, 7), Is.EqualTo(control.Randomness.NextGameplay(1, 7)));
            Assert.That(c.Randomness.NextPlanning(1, 7), Is.EqualTo(control.Randomness.NextPlanning(1, 7)));
            Assert.That(c.Randomness.NextNonGameplay(1, 7), Is.EqualTo(control.Randomness.NextNonGameplay(1, 7)));
        }
    }
}
