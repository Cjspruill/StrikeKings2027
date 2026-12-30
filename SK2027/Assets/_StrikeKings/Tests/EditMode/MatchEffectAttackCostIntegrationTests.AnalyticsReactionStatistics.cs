using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private MatchController StartReactionAnalyticsMatch(EffectCatalogTestFixture catalog,
        AnalyticsRecorder recorder, bool strict = true, string firstFighter = "Abraxas",
        float? claimDuration = null)
    {
        var baseline = CreateSettings(firstFighter, "Bones", MatchMode.PlayerVsAI, 123);
        var settings = new MatchSettings(baseline.Mode, baseline.InputScheme, baseline.Difficulty,
            baseline.Seed, baseline.CardDatabase, baseline.PlayerOneFighter, baseline.PlayerTwoFighter,
            claimDuration ?? baseline.ReactionClaimDurationSeconds, catalog.Catalog);
        var controller = strict ? MatchController.CreateReactionAware(settings) : MatchController.Create(settings);
        Assert.That(recorder.TryAttach(controller), Is.True);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        return controller;
    }

    private static AnalyticsReactionObservationStatistics ReactionStatsFor(AnalyticsRecorder r,
        MatchController c, PlayerState owner) =>
        r.ReactionObservations.Single(x => x.PlayerIndex == EffectParticipantIndex(c, owner));

    private static void AssertReactionStats(AnalyticsReactionStatistics s, int offered, int claimed,
        int declined, int timedOut, int canceled, int submitted, int resolved)
    {
        Assert.That(s.WindowsOffered, Is.EqualTo(offered));
        Assert.That(s.WindowsClaimed, Is.EqualTo(claimed));
        Assert.That(s.WindowsDeclined, Is.EqualTo(declined));
        Assert.That(s.WindowsTimedOut, Is.EqualTo(timedOut));
        Assert.That(s.WindowsCanceled, Is.EqualTo(canceled));
        Assert.That(s.ReactionsSubmitted, Is.EqualTo(submitted));
        Assert.That(s.ReactionsResolved, Is.EqualTo(resolved));
    }

    [Test]
    public void ReactionStatistics_NoLegalChoiceNeverCountsAnOffer()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r);
        var owner = EnterReactionAuthorityAttackPhase(c);
        Assert.That(c.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d).Success, Is.True);
        Assert.That(r.ReactionObservations.Sum(x => x.ObservedWindowsOffered), Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionStatistics_PendingOfferAndFirstDispositionAreSeparate(bool timeout)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        Assert.That(c.PrepareOwnTurnReaction(owner.PlayerId, 103d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        var pending = ReactionStatsFor(r, c, owner);
        Assert.That(pending.ObservedWindowsOffered, Is.EqualTo(1));
        Assert.That(pending.PendingUnclassifiedWindows, Is.EqualTo(1));
        AssertReactionStats(pending.Statistics, 0, 0, 0, 0, 0, 0, 0);
        if (!timeout)
            Assert.That(c.Reactions.TryDecline(id, owner.PlayerId, 104d), Is.True);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(106d), Is.True);
        c.ReactionScheduling.TryAdvanceAndConsume(107d);
        var final = ReactionStatsFor(r, c, owner);
        AssertReactionStats(final.Statistics, 1, 0, timeout ? 0 : 1, timeout ? 1 : 0, 0, 0, 0);
        Assert.That(final.PendingUnclassifiedWindows, Is.Zero);
        Assert.That(final.Statistics.TimeoutRate, Is.EqualTo(timeout ? 1d : 0d));
        Assert.That(final.ClaimDurationSampleCount, Is.Zero);
        Assert.That(final.AverageClaimSeconds, Is.Null);
        Assert.That(pending.PendingUnclassifiedWindows, Is.EqualTo(1));
    }

    [TestCase(0d)]
    [TestCase(0.75d)]
    [TestCase(2.5d)]
    public void ReactionStatistics_ActualClaimCountdownAndPostClaimDecline(double elapsed)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r, claimDuration: 3f);
        var owner = EnterReactionAuthorityAttackPhase(c);
        var other = GetFinisherDefender(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        var m = c.Reactions;
        Assert.That(m.TryClaim(id + 1, owner.PlayerId, 102d), Is.False);
        Assert.That(m.TryClaim(id, other.PlayerId, 102d), Is.False);
        Assert.That(m.TryClaim(id, owner.PlayerId, 102d + elapsed), Is.True);
        Assert.That(m.TryClaim(id, owner.PlayerId, 102d + elapsed), Is.False);
        var claimed = ReactionStatsFor(r, c, owner);
        AssertReactionStats(claimed.Statistics, 1, 1, 0, 0, 0, 0, 0);
        Assert.That(claimed.ClaimDurationSampleCount, Is.EqualTo(1));
        Assert.That(claimed.AverageClaimSeconds.Value, Is.EqualTo(elapsed).Within(1e-9));
        Assert.That(claimed.Statistics.ClaimRate, Is.EqualTo(1d));
        Assert.That(m.TryDecline(id, owner.PlayerId, 1000d), Is.True);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(1001d), Is.True);
        var final = ReactionStatsFor(r, c, owner);
        AssertReactionStats(final.Statistics, 1, 1, 0, 0, 0, 0, 0);
        Assert.That(final.DeclinedAfterClaim, Is.EqualTo(1));
        Assert.That(final.AverageClaimSeconds, Is.EqualTo(claimed.AverageClaimSeconds));
        Assert.That(final.AverageSelectionSeconds, Is.Null);
        Assert.That(final.SelectionDurationSampleCount, Is.Zero);
        Assert.That(claimed.DeclinedAfterClaim, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionStatistics_AbortCancelsUnclaimedOrRecordsClaimedClosure(bool claim)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        if (claim)
            Assert.That(c.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.HasTerminalEvent, Is.True);
        var final = ReactionStatsFor(r, c, owner);
        AssertReactionStats(final.Statistics, 1, claim ? 1 : 0, 0, 0, claim ? 0 : 1, 0, 0);
        Assert.That(final.CanceledAfterClaim, Is.EqualTo(claim ? 1 : 0));
        Assert.That(final.PendingUnclassifiedWindows, Is.Zero);
        long cursor = r.AcceptedEventCount;
        c.AbortMatch();
        foreach (var entry in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)r).OnGameplayEvent(entry);
        Assert.That(r.AcceptedEventCount, Is.EqualTo(cursor));
        AssertReactionStats(ReactionStatsFor(r, c, owner).Statistics, 1, claim ? 1 : 0,
            0, 0, claim ? 0 : 1, 0, 0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionStatistics_CommittedSelectionFinalizationIsIndependentOfEffectSuccess(bool failEffect)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r, strict: !failEffect);
        PlayerState owner;
        if (failEffect)
        {
            ClearSchedulingFixtureHandSpecials(c);
            owner = BeginTurn(c);
            ClearSchedulingFixtureHandSpecials(c);
            EnterAttackPhase(c);
        }
        else
            owner = EnterReactionAuthorityAttackPhase(c);

        var card = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        var m = c.Reactions;
        Assert.That(m.TryClaim(id, owner.PlayerId, 103d), Is.True);
        var choice = GetGregChoice(m, id, owner, card);
        Assert.That(m.TryCommitSelection(id + 1, owner.PlayerId, choice).WasCommitted, Is.False);
        var result = m.TryCommitSelection(id, owner.PlayerId, choice);
        Assert.That(result.WasCommitted, Is.True);
        var submitted = ReactionStatsFor(r, c, owner);
        // Drain the real commitment before asserting analytics; preserve the
        // 11.3.9 hotfix's disposal safety on failure injection.
        bool markedFailed = failEffect && result.Commitment.TryMarkUnexecutedEffectFailed();
        var finalized = m.TryCompleteSelection(id);
        Assert.That(finalized.WasFinalized, Is.True);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(104d), Is.True);
        Assert.That(markedFailed, Is.EqualTo(failEffect));
        Assert.That(finalized.Success, Is.EqualTo(!failEffect));
        Assert.That(c.IsResolving, Is.False);
        Assert.That(m.TryCompleteSelection(id).Success, Is.False);
        AssertReactionStats(submitted.Statistics, 1, 1, 0, 0, 0, 1, 0);
        var s = ReactionStatsFor(r, c, owner);
        AssertReactionStats(s.Statistics, 1, 1, 0, 0, 0, 1, 1);
        Assert.That(s.Statistics.ReactionResolutionRate, Is.EqualTo(1d));
        Assert.That(s.SelectionDurationSampleCount, Is.Zero);
        Assert.That(s.AverageSelectionSeconds, Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionStatistics_GregSecondSelectionOrDeclineUsesOneClaim(bool declineSecond)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r, strict: false, firstFighter: "Greg");
        var owner = PrepareGregOwnTurn(c);
        ClearSchedulingFixtureHandSpecials(c);
        var first = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(c, owner, SpecialType.Calculate);
        var m = c.Reactions;
        int id = OpenGregContinuationWindow(m, CreateManagerOwnContext(c));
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
        var final = ReactionStatsFor(r, c, owner);
        AssertReactionStats(final.Statistics, 1, 1, 0, 0, 0,
            declineSecond ? 1 : 2, declineSecond ? 1 : 2);
        Assert.That(final.ClaimDurationSampleCount, Is.EqualTo(1));
        Assert.That(final.WindowsWithAdditionalSelections, Is.EqualTo(declineSecond ? 0 : 1));
        Assert.That(final.AdditionalReactionsSubmitted, Is.EqualTo(declineSecond ? 0 : 1));
        Assert.That(final.AdditionalReactionsResolved, Is.EqualTo(declineSecond ? 0 : 1));
        Assert.That(final.DeclinedAfterClaim, Is.EqualTo(declineSecond ? 1 : 0));

        var acc = new AnalyticsReactionAccumulator();
        var events = c.CreateGameplayHistorySnapshot().Events;
        foreach (var entry in events)
        {
            acc.Accumulate(entry);
            acc.Accumulate(entry);
        }
        foreach (var entry in events)
            acc.Accumulate(entry);
        var replay = acc.CreateObservationSnapshot().Single(x => x.PlayerIndex == final.PlayerIndex);
        AssertReactionStats(replay.Statistics, 1, 1, 0, 0, 0,
            declineSecond ? 1 : 2, declineSecond ? 1 : 2);
        // Raw events have no claim duration. Replay must not fabricate timing.
        Assert.That(replay.ClaimDurationSampleCount, Is.Zero);
        Assert.That(replay.AverageClaimSeconds, Is.Null);
    }

    [Test]
    public void ReactionStatistics_OpponentWindowBelongsToAuthorizedResponder()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r, strict: false);
        var attacker = BeginTurn(c);
        var defender = GetFinisherDefender(c);
        ClearSchedulingFixtureHandSpecials(c);
        PrepareActualSpecialCard(c, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(c, attacker, 12);
        EnterAttackPhase(c);
        Assert.That(c.DeclareAttackSequenceWithReactions(attacker.PlayerId,
            defender.PlayerId, sequence, 100d).Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int id = AssertScheduledDecision(c, defender.PlayerId);
        DeclineScheduledDecision(c, id, defender.PlayerId, 101d);
        var declared = c.DeclareAttackSequenceWithReactions(attacker.PlayerId,
            defender.PlayerId, sequence, 102d);
        Assert.That(declared.Success, Is.True);
        FinishAttempt(c, declared.Session, BeginAttempt(c, declared.Session, 0));
        AssertReactionStats(ReactionStatsFor(r, c, defender).Statistics, 1, 0, 1, 0, 0, 0, 0);
        AssertReactionStats(ReactionStatsFor(r, c, attacker).Statistics, 0, 0, 0, 0, 0, 0, 0);
    }

    [Test]
    public void ReactionStatistics_DetachmentRetainsPendingOfferWithoutInventingDisposition()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        OpenLifecycleOwnReaction(c, owner);
        Assert.That(r.TryDetach(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        var s = ReactionStatsFor(r, c, owner);
        Assert.That(s.ObservedWindowsOffered, Is.EqualTo(1));
        Assert.That(s.PendingUnclassifiedWindows, Is.EqualTo(1));
        AssertReactionStats(s.Statistics, 0, 0, 0, 0, 0, 0, 0);
    }
}
