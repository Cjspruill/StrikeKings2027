using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void FinalAudit_ActualReadyTimerClassifiesDeclineAndTimeoutSeparately(bool timeout)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true,
            localPersistenceEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r, claimDuration: 3f);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        Assert.That(c.PrepareOwnTurnReaction(owner.PlayerId, 103d), Is.EqualTo(MatchCommandOutcome.PendingReaction));
        if (!timeout) Assert.That(c.Reactions.TryDecline(id, owner.PlayerId, 104d), Is.True);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(106d), Is.True);
        c.ReactionScheduling.TryAdvanceAndConsume(107d);
        var observed = ReactionStatsFor(r, c, owner);
        Assert.That(observed.PreClaimDeclineDurationSampleCount, Is.EqualTo(timeout ? 0 : 1));
        Assert.That(observed.TimeoutDurationSampleCount, Is.EqualTo(timeout ? 1 : 0));
        Assert.That(observed.SelectionDurationSampleCount, Is.Zero);
        Assert.That(observed.PostClaimDeclineDurationSampleCount, Is.Zero);
        if (timeout) Assert.That(observed.AverageTimeoutSeconds, Is.EqualTo(3d));
        else
        {
            Assert.That(observed.AveragePreClaimDeclineSeconds.HasValue, Is.True);
            Assert.That(observed.AveragePreClaimDeclineSeconds.Value, Is.InRange(0d, 3d));
        }
        Assert.That(c.CanAbortMatch(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        var capture = AnalyticsStorageIntegrationTests.RoundTrip(r.CaptureClosure).Capture;
        var evt = capture.EventTimeline.Events.Single(e => e.ReactionWindowId == id &&
            e.EventType == (timeout ? GameplayEventType.ReactionWindowTimedOut : GameplayEventType.ReactionWindowDeclined).ToString());
        Assert.That(timeout ? evt.TimeoutElapsedSeconds : evt.PreClaimDeclineElapsedSeconds,
            Is.EqualTo(timeout ? observed.AverageTimeoutSeconds : observed.AveragePreClaimDeclineSeconds));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FinalAudit_RealGregTimedSelectionAndLateDeclineRoundTripAndAggregate(bool declineSecond)
    {
        using var catalog = new EffectCatalogTestFixture();
        var original = CreateSettings("Greg", "Bones", MatchMode.LocalPlayerVsPlayer, 123);
        var settings = new MatchSettings(original.Mode, original.InputScheme, original.Difficulty,
            original.Seed, original.CardDatabase, original.PlayerOneFighter, original.PlayerTwoFighter,
            3f, catalog.Catalog);
        using var c = MatchController.Create(settings);
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true,
            localPersistenceEnabled: true), "final-audit", "rules");
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(r.TryEnableActiveGameplayTiming(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = PrepareGregOwnTurn(c);
        ClearSchedulingFixtureHandSpecials(c);
        var first = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(c, owner, SpecialType.Calculate);
        var m = c.Reactions;
        Assert.That(m.OpenReaction(CreateManagerOwnContext(c), 100d), Is.EqualTo(ReactionOpenOutcome.Opened));
        int id = (int)m.CurrentWindowId;
        Assert.That(m.TryConfirmReadiness(id, owner.PlayerId, 100d), Is.True);
        Assert.That(m.TryClaim(id, owner.PlayerId, 101d), Is.True);
        Assert.That(m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, first)).WindowContinues, Is.True);
        if (declineSecond) Assert.That(m.TryDecline(id, owner.PlayerId, 102d), Is.True);
        else Assert.That(m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, second)).Success, Is.True);
        Assert.That(m.TryConsumeClosure(id, out _), Is.True);
        var loser = c.Match.GetOpponent(owner.PlayerId);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);

        int seat = EffectParticipantIndex(c, owner);
        var capture = AnalyticsStorageIntegrationTests.RoundTrip(r.CaptureClosure).Capture;
        var o = capture.ReactionObservations.Single(x => x.PlayerIndex == seat);
        Assert.That(o.ClaimDurationSampleCount, Is.EqualTo(1));
        Assert.That(o.SelectionDurationSampleCount, Is.EqualTo(declineSecond ? 1 : 2));
        Assert.That(o.AverageSelectionSeconds.HasValue, Is.True);
        Assert.That(o.AverageSelectionSeconds.Value, Is.GreaterThanOrEqualTo(0d));
        Assert.That(o.PostClaimDeclineDurationSampleCount, Is.EqualTo(declineSecond ? 1 : 0));
        Assert.That(o.PreClaimDeclineDurationSampleCount, Is.Zero);
        Assert.That(capture.EventTimeline.Events.Count(x => x.SelectionElapsedSeconds.HasValue),
            Is.EqualTo(declineSecond ? 1 : 2));
        Assert.That(capture.EventTimeline.Events.Count(x => x.PostClaimDeclineElapsedSeconds.HasValue),
            Is.EqualTo(declineSecond ? 1 : 0));
        var row = AnalyzeReactionBalanceCapture(r).ReactionSummaries[seat];
        Assert.That(row.SelectionDurationSampleCount, Is.EqualTo(o.SelectionDurationSampleCount));
        Assert.That(row.AverageSelectionSeconds, Is.EqualTo(o.AverageSelectionSeconds));
        Assert.That(row.PostClaimDeclineDurationSampleCount, Is.EqualTo(o.PostClaimDeclineDurationSampleCount));
        Assert.That(capture.ActiveGameplayDuration.HasValue, Is.True);

        // Legacy records omit supplemental timing fields and remain readable.
        var wire = AnalyticsStorageWire.Envelope.From(capture);
        wire.EventTimeline = null;
        var obs = wire.ReactionObservations.Single(x => x.Statistics.PlayerIndex == seat);
        obs.SelectionDurationSampleCount = 0; obs.AverageSelectionSeconds = null;
        obs.PostClaimDeclineDurationSampleCount = 0; obs.AveragePostClaimDeclineSeconds = null;
        Assert.That(wire.ToCapture().ReactionObservations.Single(x => x.PlayerIndex == seat)
            .AverageSelectionSeconds, Is.Null);
        obs.SelectionDurationSampleCount = o.Statistics.ReactionsSubmitted + 1;
        obs.AverageSelectionSeconds = 1;
        Assert.Throws<System.Runtime.Serialization.SerializationException>(() => wire.ToCapture());
    }
}
