using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static GameplayEvent[] ReactionHistory(MatchController c)
        => c.CreateGameplayHistorySnapshot().Events.Where(e =>
            e.Payload is ReactionWindowGameplayEventPayload ||
            e.Payload is ReactionGameplayEventPayload).ToArray();

    private static void AssertReactionTypes(MatchController c,
        params GameplayEventType[] expected)
        => Assert.That(ReactionHistory(c).Select(e => e.EventType),
            Is.EqualTo(expected));

    [Test]
    public void ReactionHistory_NoEligibleChoiceDoesNotPublish()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartReactionAuthorityMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(c);
        Assert.That(c.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d).Success,
            Is.True);
        AssertReactionTypes(c);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionHistory_OfferRetryAndDeclineOrTimeoutPublishOnce(bool timeout)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartReactionAuthorityMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        Assert.That(c.PrepareOwnTurnReaction(owner.PlayerId, 103d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered);
        var offered = ReactionHistory(c).Single();
        var payload = (ReactionWindowGameplayEventPayload)offered.Payload;
        Assert.That(payload.ReactionWindowId, Is.EqualTo(id));
        Assert.That(payload.WindowType, Is.EqualTo(SpecialActivationTiming.OwnTurnOpenPhase.ToString()));
        Assert.That(payload.AttackSequenceId, Is.Null);
        Assert.That(payload.AttackIndex, Is.Null);
        Assert.That(offered.TurnNumber, Is.EqualTo(c.TurnNumber));
        Assert.That(offered.RoundNumber, Is.EqualTo(c.RoundNumber));
        Assert.That(offered.SourcePlayerIndex, Is.EqualTo(EffectParticipantIndex(c, owner)));
        Assert.That(offered.TargetPlayerIndex, Is.Null);

        if (!timeout)
            Assert.That(c.Reactions.TryDecline(id, owner.PlayerId, 104d), Is.True);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(106d), Is.True);
        c.ReactionScheduling.TryAdvanceAndConsume(107d);
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
            timeout ? GameplayEventType.ReactionWindowTimedOut :
                GameplayEventType.ReactionWindowDeclined);
        Assert.That(((ReactionWindowGameplayEventPayload)ReactionHistory(c)[1].Payload)
            .ReactionWindowId, Is.EqualTo(id));
    }

    [Test]
    public void ReactionHistory_InvalidClaimsAndDeclinesDoNotPublish()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartReactionAuthorityMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(c);
        var other = GetFinisherDefender(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        var m = c.Reactions;
        Assert.That(m.TryClaim(id + 1, owner.PlayerId, 103d), Is.False);
        Assert.That(m.TryClaim(id, other.PlayerId, 103d), Is.False);
        Assert.That(m.TryDecline(id, other.PlayerId, 103d), Is.False);
        Assert.That(m.TryCancel(id), Is.False);
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered);
        Assert.That(m.TryClaim(id, owner.PlayerId, 103d), Is.True);
        Assert.That(m.TryClaim(id, owner.PlayerId, 103d), Is.False);
        Assert.That(m.TryDecline(id, owner.PlayerId, 102d), Is.False);
        Assert.That(m.TryDecline(id, owner.PlayerId, 1000d), Is.True);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(1001d), Is.True);
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
            GameplayEventType.ReactionWindowClaimed, GameplayEventType.ReactionWindowDeclined);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionHistory_AbortCancelsOpenOrClaimedWindow(bool claim)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartReactionAuthorityMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        if (claim)
            Assert.That(c.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        if (claim)
            AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
                GameplayEventType.ReactionWindowClaimed, GameplayEventType.ReactionWindowCanceled);
        else
            AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
                GameplayEventType.ReactionWindowCanceled);
        Assert.That(((ReactionWindowGameplayEventPayload)ReactionHistory(c).Last().Payload)
            .ReactionWindowId, Is.EqualTo(id));
    }

    [Test]
    public void ReactionHistory_StaleClaimPublishesCancellationWithOriginalCoordinates()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartReactionAuthorityMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        Assert.That(c.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);
        Assert.That(c.Match.TryAdvancePhase(MatchPhase.Cleanup), Is.True);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(104d), Is.True);
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
            GameplayEventType.ReactionWindowClaimed, GameplayEventType.ReactionWindowCanceled);
        var events = ReactionHistory(c);
        Assert.That(events[2].TurnNumber, Is.EqualTo(events[0].TurnNumber));
        Assert.That(events[2].RoundNumber, Is.EqualTo(events[0].RoundNumber));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionHistory_CommitAndFinalizationShareIdentity(bool failEffect)
    {
        using var catalog = new EffectCatalogTestFixture();
        // Strict matches forbid external failure injection. Use the legacy
        // fixture only for the deliberately failed committed effect, while
        // retaining its match-owned scheduler and manager for publication.
        using var c = failEffect
            ? StartFinisherCatalogMatch(catalog)
            : StartReactionAuthorityMatch(catalog);
        PlayerState owner;
        if (failEffect)
        {
            ClearSchedulingFixtureHandSpecials(c);
            owner = BeginTurn(c);
            ClearSchedulingFixtureHandSpecials(c);
            EnterAttackPhase(c);
        }
        else
        {
            owner = EnterReactionAuthorityAttackPhase(c);
        }
        var card = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        var m = c.Reactions;
        Assert.That(m.TryClaim(id, owner.PlayerId, 103d), Is.True);
        var choice = GetGregChoice(m, id, owner, card);
        Assert.That(m.TryCommitSelection(id + 1, owner.PlayerId, choice).WasCommitted, Is.False);
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
            GameplayEventType.ReactionWindowClaimed);
        var result = m.TryCommitSelection(id, owner.PlayerId, choice);
        Assert.That(result.WasCommitted, Is.True);
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
            GameplayEventType.ReactionWindowClaimed, GameplayEventType.ReactionSubmitted);
        bool markedFailed = failEffect &&
            result.Commitment.TryMarkUnexecutedEffectFailed();
        var completed = m.TryCompleteSelection(id);
        Assert.That(completed.WasFinalized, Is.True);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(104d), Is.True);
        // Assert after finalization/closure, so a failure-injection assertion
        // cannot strand a live commitment and mask itself in Dispose().
        Assert.That(markedFailed, Is.EqualTo(failEffect));
        Assert.That(completed.Success, Is.EqualTo(!failEffect));
        Assert.That(completed.Finalization.WasEffectResolved, Is.EqualTo(!failEffect));
        Assert.That(c.IsResolving, Is.False);
        Assert.That(m.TryCompleteSelection(id).Success, Is.False);
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
            GameplayEventType.ReactionWindowClaimed, GameplayEventType.ReactionSubmitted,
            GameplayEventType.ReactionResolved);
        var events = ReactionHistory(c);
        var submitted = (ReactionGameplayEventPayload)events[2].Payload;
        var resolved = (ReactionGameplayEventPayload)events[3].Payload;
        Assert.That(submitted.ReactionId, Is.GreaterThan(0));
        Assert.That(resolved.ReactionId, Is.EqualTo(submitted.ReactionId));
        Assert.That(resolved.ReactionWindowId, Is.EqualTo(id));
        Assert.That(resolved.ReactionType, Is.EqualTo("Special:Flow"));
        Assert.That(resolved.CardId, Is.EqualTo(card.CardId));
        Assert.That(resolved.CardInstanceId, Is.EqualTo(card.InstanceId));
        Assert.That(resolved.HasCard, Is.True);
        Assert.That(events[3].SourcePlayerIndex, Is.EqualTo(EffectParticipantIndex(c, owner)));
        Assert.That(events[3].TargetPlayerIndex, Is.Null);
    }

    [Test]
    public void ReactionHistory_GregUsesTwoDistinctReactionsUnderOneClaim()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = CreateGregContinuationMatch(catalog);
        var owner = PrepareGregOwnTurn(c);
        ClearSchedulingFixtureHandSpecials(c);
        var first = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(c, owner, SpecialType.Calculate);
        var m = c.Reactions;
        int id = OpenGregContinuationWindow(m, CreateManagerOwnContext(c));
        var a = m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, first));
        Assert.That(a.Success, Is.True);
        Assert.That(a.WindowContinues, Is.True);
        var b = m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, second));
        Assert.That(b.Success, Is.True);
        Assert.That(b.WindowContinues, Is.False);
        Assert.That(m.TryConsumeClosure(id, out _), Is.True);
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
            GameplayEventType.ReactionWindowClaimed, GameplayEventType.ReactionSubmitted,
            GameplayEventType.ReactionResolved, GameplayEventType.ReactionSubmitted,
            GameplayEventType.ReactionResolved);
        var entries = ReactionHistory(c).Skip(2)
            .Select(e => (ReactionGameplayEventPayload)e.Payload).ToArray();
        Assert.That(entries[0].ReactionId, Is.EqualTo(entries[1].ReactionId));
        Assert.That(entries[2].ReactionId, Is.EqualTo(entries[3].ReactionId));
        Assert.That(entries[0].ReactionId, Is.Not.EqualTo(entries[2].ReactionId));
        Assert.That(entries.All(e => e.ReactionWindowId == id), Is.True);
    }

    [Test]
    public void ReactionHistory_IsolatedLegacyManagerDoesNotPublish()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartReactionManagerMatch(catalog);
        PrepareActualSpecialCard(c, c.ActivePlayer, SpecialType.Calculate);
        var isolated = new ReactionManager(c);
        Assert.That(isolated.OpenReaction(CreateManagerOwnContext(c), 100d),
            Is.EqualTo(ReactionOpenOutcome.Opened));
        int id = isolated.CurrentWindowId.Value;
        Assert.That(isolated.TryCancel(id), Is.True);
        Assert.That(isolated.TryConsumeClosure(id, out _), Is.True);
        AssertReactionTypes(c);
    }

    [Test]
    public void ReactionHistory_OpponentWindowSeparatesSourceAndTarget()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartFinisherCatalogMatch(catalog);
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
        var offered = ReactionHistory(c).Single();
        Assert.That(offered.SourcePlayerIndex, Is.EqualTo(EffectParticipantIndex(c, defender)));
        Assert.That(offered.TargetPlayerIndex, Is.EqualTo(EffectParticipantIndex(c, attacker)));
        Assert.That(((ReactionWindowGameplayEventPayload)offered.Payload).WindowType,
            Is.EqualTo(SpecialActivationTiming.OpponentBeforeCommitment.ToString()));
        DeclineScheduledDecision(c, id, defender.PlayerId, 101d);
        var declared = c.DeclareAttackSequenceWithReactions(attacker.PlayerId,
            defender.PlayerId, sequence, 102d);
        Assert.That(declared.Success, Is.True);
        FinishAttempt(c, declared.Session, BeginAttempt(c, declared.Session, 0));
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
            GameplayEventType.ReactionWindowDeclined);
    }

    [Test]
    public void ReactionHistory_LiveWindowPreservesSequenceAndAttemptIdentity()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartFinisherCatalogMatch(catalog);
        var attacker = BeginTurn(c);
        var defender = GetFinisherDefender(c);
        ClearSchedulingFixtureHandSpecials(c);
        PrepareActualSpecialCard(c, defender, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);
        var sequence = PrepareDamageSequence(c, attacker, 12);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        var execution = BeginAttempt(c, session, 0);
        Assert.That(c.ResolveAttackContactWithReactions(session, execution, 100d).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int id = AssertScheduledDecision(c, defender.PlayerId);
        Assert.That(c.ResolveAttackContactWithReactions(session, execution, 101d).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        var offered = ReactionHistory(c).Single();
        var payload = (ReactionWindowGameplayEventPayload)offered.Payload;
        Assert.That(payload.ReactionWindowId, Is.EqualTo(id));
        Assert.That(payload.AttackSequenceId, Is.EqualTo(session.Chain.SequenceId));
        Assert.That(payload.AttackIndex, Is.EqualTo(0));
        Assert.That(offered.SourcePlayerIndex, Is.EqualTo(EffectParticipantIndex(c, defender)));
        Assert.That(offered.TargetPlayerIndex, Is.EqualTo(EffectParticipantIndex(c, attacker)));
        double expiredAt = 101d + c.Settings.ReactionClaimDurationSeconds;
        var contact = c.ResolveAttackContactWithReactions(session, execution, expiredAt);
        Assert.That(contact.Success, Is.True);
        Assert.That(c.FinalizeAttackAttemptWithReactions(session,
            contact.OperationResult.Value.Attack, expiredAt + 1d).Success, Is.True);
        AssertReactionTypes(c, GameplayEventType.ReactionWindowOffered,
            GameplayEventType.ReactionWindowTimedOut);
        var timeout = (ReactionWindowGameplayEventPayload)ReactionHistory(c)[1].Payload;
        Assert.That(timeout.AttackSequenceId, Is.EqualTo(payload.AttackSequenceId));
        Assert.That(timeout.AttackIndex, Is.EqualTo(payload.AttackIndex));
    }
}
