using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static PlayerState AcceptanceEnterAttack(
        MatchController controller, ref double time)
    {
        PlayerState owner = controller.ActivePlayer;
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(controller.ResolveBeginDrawWithReactions(owner.PlayerId, time++).Success,
            Is.True);
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(controller.CompleteEnergyPhaseWithReactions(owner.PlayerId, time++).Success,
            Is.True);
        return owner;
    }

    private static void AcceptanceFinishCleanupAndEnd(
        MatchController controller, PlayerState owner, ref double time)
    {
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        // No additional fixture-only Specials during this end-of-turn path.
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(controller.ResolveCleanupExchangeWithReactions(owner.PlayerId, null, time++).Success,
            Is.True);
        int required = controller.GetRequiredCleanupDiscardCount(owner.PlayerId).Value;
        var discard = controller.GetEligibleMandatoryCleanupCards(owner.PlayerId)
            .Take(required).Select(card => card.InstanceId).ToArray();
        Assert.That(controller.ResolveMandatoryCleanupWithReactions(owner.PlayerId, discard, time++).Success,
            Is.True);
        Assert.That(controller.CompleteEndPhaseWithReactions(owner.PlayerId, time++).Success,
            Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ReactionAcceptance_ReentrantSelectionCannotPoisonSchedulerClock()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(controller, owner);
        var manager = controller.Reactions;

        MatchCommandOutcome? command = null;
        bool? directAdvance = null;
        ReactionSelectionOutcome? nestedSelection = null;
        Action<CardInstance, CardZone, CardZone> callback = (item, from, to) =>
        {
            if (item.InstanceId != card.InstanceId || to != CardZone.Resolving)
                return;

            // An event subscriber is observational, not a new gameplay
            // command source. Deliberately inject a far-future time.
            command = controller.CompleteAttackPhaseWithReactions(
                owner.PlayerId, 10000d).Outcome;
            directAdvance = controller.ReactionScheduling.TryAdvanceAndConsume(10001d);
            nestedSelection = manager.TryCompleteSelection(id).Outcome;
        };

        controller.ZoneManager.OnCardZoneChanged += callback;
        try
        {
            SelectScheduledSpecial(controller, id, owner, card, 103d);
        }
        finally
        {
            controller.ZoneManager.OnCardZoneChanged -= callback;
        }

        Assert.That(command, Is.EqualTo(MatchCommandOutcome.CommandInProgress));
        Assert.That(directAdvance, Is.False);
        Assert.That(nestedSelection, Is.EqualTo(ReactionSelectionOutcome.ResolutionInProgress));

        // The original clock remains valid, and the window is consumed once.
        Assert.That(controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 104d).Success,
            Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Resolved, 1);
        AssertGregAllowance(controller, owner, 1, 1);
    }

    [Test]
    public void ReactionAcceptance_ZonePublicationCannotCommitOrAdvanceClock()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(controller, owner);
        var manager = controller.Reactions;
        Assert.That(manager.TryClaim(id, owner.PlayerId, 103d), Is.True);
        var choice = GetGregChoice(manager, id, owner, card);
        var unrelatedCard = owner.GetCardsInZone(CardZone.DrawPile)
            .First(item => item.CardType == CardType.Energy);

        ReactionSelectionOutcome? selection = null;
        MatchCommandOutcome? timed = null;
        bool? direct = null;
        Action<CardInstance, CardZone, CardZone> callback = (item, from, to) =>
        {
            if (item.InstanceId != unrelatedCard.InstanceId)
                return;

            selection = manager.TryCommitSelection(id, owner.PlayerId, choice).Outcome;
            timed = controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 5000d).Outcome;
            direct = controller.ReactionScheduling.TryAdvanceAndConsume(5001d);
        };

        controller.ZoneManager.OnCardZoneChanged += callback;
        try
        {
            Assert.That(controller.ZoneManager.TryTransferCard(
                unrelatedCard.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        }
        finally
        {
            controller.ZoneManager.OnCardZoneChanged -= callback;
        }

        Assert.That(selection, Is.EqualTo(ReactionSelectionOutcome.ResolutionInProgress));
        Assert.That(timed, Is.EqualTo(MatchCommandOutcome.CommandInProgress));
        Assert.That(direct, Is.False);
        Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.Claimed));
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
        AssertGregAllowance(controller, owner, 1, 0);

        Assert.That(manager.TrySelectReactionChoice(id, owner.PlayerId, choice).Success,
            Is.True);
        Assert.That(controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 104d).Success,
            Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Resolved, 1);
    }

    [Test]
    public void ReactionAcceptance_CleanupExchangeCanDrawNewEligibleSpecial()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        Assert.That(controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d).Success,
            Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));

        // Leave exactly one known Special in the draw pile. Exchange
        // really draws it through the production cleanup command.
        var pile = owner.GetCardsInZone(CardZone.DrawPile).ToArray();
        var special = pile.First(item => item.CardType == CardType.Special);
        var serialized = new SerializedObject(special.Definition);
        serialized.FindProperty("specialType").intValue = (int)SpecialType.DigDeep;
        serialized.FindProperty("triggers").intValue = (int)SpecialTrigger.OwnTurn;
        serialized.FindProperty("energyCost").intValue = 0;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        foreach (var item in pile)
        {
            if (item.InstanceId == special.InstanceId)
                continue;
            Assert.That(controller.ZoneManager.TryTransferCard(
                item.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);
        }

        Assert.That(owner.DeckCount, Is.EqualTo(1));
        var exchange = controller.GetEligibleCleanupExchangeCards(owner.PlayerId).First();
        Assert.That(exchange.CardType, Is.Not.EqualTo(CardType.Special));

        // There is no eligible Special before the exchange.
        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 103d),
            Is.EqualTo(MatchCommandOutcome.Completed));
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.ReactionScheduling.LastOpenOutcome,
            Is.EqualTo(ReactionOpenOutcome.NoEligibleChoices));

        Assert.That(controller.ResolveCleanupExchangeWithReactions(
            owner.PlayerId, exchange.InstanceId, 104d).Success, Is.True);
        Assert.That(controller.ZoneManager.GetZone(special.InstanceId), Is.EqualTo(CardZone.Hand));

        // An empty scan is NOT a decline. At the next legal action,
        // offer the newly drawn Dig Deep before hand-limit cleanup.
        int required = controller.GetRequiredCleanupDiscardCount(owner.PlayerId).Value;
        int[] discard = controller.GetEligibleMandatoryCleanupCards(owner.PlayerId)
            .Take(required).Select(item => item.InstanceId).ToArray();

        var pending = controller.ResolveMandatoryCleanupWithReactions(
            owner.PlayerId, discard, 105d);

        Assert.That(pending.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int id = AssertScheduledDecision(controller, owner.PlayerId);
        Assert.That(controller.Reactions.TryClaim(id, owner.PlayerId, 106d), Is.True);
        Assert.That(controller.Reactions.GetClaimedChoices(id, owner.PlayerId)
            .Any(choice => choice.CardInstanceId == special.InstanceId), Is.True);
        Assert.That(controller.Reactions.TryDecline(id, owner.PlayerId, 107d), Is.True);

        // A real decline is recorded, so the same phase does not reprompt.
        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 108d),
            Is.EqualTo(MatchCommandOutcome.Completed));
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Declined, 0);
        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 109d),
            Is.EqualTo(MatchCommandOutcome.Completed));

        Assert.That(controller.ResolveMandatoryCleanupWithReactions(
            owner.PlayerId, discard, 110d).Success, Is.True);
        Assert.That(controller.CompleteEndPhaseWithReactions(owner.PlayerId, 111d).Success,
            Is.True);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse, true)]
    [TestCase(MatchInputScheme.TwoGamepads, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, false)]
    public void ReactionAcceptance_LocalOwnershipAndUntimedSelection(
        MatchInputScheme input, bool requiresReadiness)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(
            catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, input);
        PlayerState attacker = EnterReactionAuthorityAttackPhase(controller);
        PlayerState defender = GetFinisherDefender(controller);
        var intimidate = PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        var waiting = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d);
        Assert.That(waiting.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        var manager = controller.Reactions;
        int id = (int)manager.CurrentWindowId;
        Assert.That(manager.DecisionOwnerId, Is.EqualTo(defender.PlayerId));
        Assert.That(manager.CanProcessTurnDecision(attacker.PlayerId), Is.False);
        Assert.That(manager.CurrentState, Is.EqualTo(requiresReadiness
            ? ReactionWindowState.AwaitingReadiness : ReactionWindowState.Available));

        double now = 103d;
        if (requiresReadiness)
        {
            // Shared input must wait even arbitrarily long for the
            // authorized receiving player to confirm readiness.
            Assert.That(controller.DeclareAttackSequenceWithReactions(
                attacker.PlayerId, defender.PlayerId, sequence, 500d).Outcome,
                Is.EqualTo(MatchCommandOutcome.PendingReaction));
            Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
            Assert.That(manager.TryConfirmReadiness(id, attacker.PlayerId, 501d), Is.False);
            Assert.That(manager.TryClaim(id, defender.PlayerId, 501d), Is.False);
            Assert.That(manager.TryConfirmReadiness(id, defender.PlayerId, 501d), Is.True);
            Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.Available));
            Assert.That(manager.RemainingClaimSeconds.Value,
                Is.EqualTo(controller.Settings.ReactionClaimDurationSeconds).Within(0.000001d));
            now = 502d;
        }

        int handBefore = defender.HandCount;
        int energyBefore = defender.Energy.AvailableEnergy;
        Assert.That(manager.TryClaim(id, attacker.PlayerId, now), Is.False);
        Assert.That(manager.TryClaim(id, defender.PlayerId, now), Is.True);
        double remaining = manager.RemainingClaimSeconds.Value;
        Assert.That(manager.TryClaim(id, defender.PlayerId, now), Is.False);
        Assert.That(manager.GetClaimedChoices(id, attacker.PlayerId), Is.Empty);
        Assert.That(defender.HandCount, Is.EqualTo(handBefore));
        Assert.That(defender.Energy.AvailableEnergy, Is.EqualTo(energyBefore));
        AssertGregAllowance(controller, defender, 1, 0);

        // Claimed selection has no deadline even though timed commands
        // continue to observe the same monotonic clock.
        now += 1000d;
        Assert.That(controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, now).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.Claimed));
        Assert.That(manager.RemainingClaimSeconds.Value, Is.EqualTo(remaining));

        var choice = GetGregChoice(manager, id, defender, intimidate);
        Assert.That(manager.TrySelectReactionChoice(id, attacker.PlayerId, choice).Success,
            Is.False);
        Assert.That(manager.TrySelectReactionChoice(id, defender.PlayerId, choice).Success,
            Is.True);

        // The original attack is revalidated after opponent Intimidate.
        var rejected = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, now + 1d);
        Assert.That(rejected.Outcome, Is.EqualTo(MatchCommandOutcome.PhaseRejected));
        Assert.That(rejected.WasCommitted, Is.False);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Resolved, 1);
        Assert.That(manager.CanProcessTurnDecision(attacker.PlayerId), Is.True);
        Assert.That(controller.ZoneManager.GetZone(sequence.Selections[0].CardInstanceId),
            Is.EqualTo(CardZone.Hand));
        Assert.That(controller.ZoneManager.GetZone(intimidate.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));
        AssertGregAllowance(controller, defender, 1, 1);
    }

    [Test]
    public void ReactionAcceptance_AllowancesPersistThroughRoundThenReset()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        double now = 100d;
        PlayerState first = AcceptanceEnterAttack(controller, ref now);
        int startRound = controller.RoundNumber;
        int startTurn = controller.TurnNumber;
        PlayerState second = controller.Match.GetOpponent(first.PlayerId);

        var flow = PrepareActualSpecialCard(controller, first, SpecialType.Flow);
        int firstId = OpenLifecycleOwnReaction(controller, first, now++);
        SelectScheduledSpecial(controller, firstId, first, flow, now++);
        Assert.That(controller.CompleteAttackPhaseWithReactions(first.PlayerId, now++).Success,
            Is.True);
        AssertGregAllowance(controller, first, 1, 1);
        AssertLifecycleDrained(controller, firstId, ReactionWindowCloseReason.Resolved, 1);
        AcceptanceFinishCleanupAndEnd(controller, first, ref now);

        Assert.That(controller.ActivePlayer, Is.SameAs(second));
        Assert.That(controller.TurnNumber, Is.EqualTo(startTurn + 1));
        Assert.That(controller.RoundNumber, Is.EqualTo(startRound));
        Assert.That(AcceptanceEnterAttack(controller, ref now), Is.SameAs(second));

        var block = PrepareActualSpecialCard(controller, first, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);
        var otherFlow = PrepareActualSpecialCard(controller, second, SpecialType.Flow);
        int secondId = OpenLifecycleOwnReaction(controller, second, now++);
        Assert.That(secondId, Is.GreaterThan(firstId));
        SelectScheduledSpecial(controller, secondId, second, otherFlow, now++);
        AssertGregAllowance(controller, first, 1, 1);
        AssertGregAllowance(controller, second, 1, 1);

        var sequence = PrepareDamageSequence(controller, second, 12);
        var declared = controller.DeclareAttackSequenceWithReactions(
            second.PlayerId, first.PlayerId, sequence, now++);
        Assert.That(declared.Success, Is.True);
        var session = declared.Session;
        var begun = controller.BeginAttackAttemptWithReactions(session, 0, now++);
        Assert.That(begun.Success, Is.True);

        // First player already spent the round allowance on the
        // previous turn: no before-damage Block window may open.
        var contact = controller.ResolveAttackContactWithReactions(
            session, begun.OperationResult.Value.Execution, now++);
        Assert.That(contact.Success, Is.True);
        Assert.That(contact.OperationResult.Value.Attack.DurabilityLost, Is.EqualTo(12));
        Assert.That(controller.ZoneManager.GetZone(block.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.FinalizeAttackAttemptWithReactions(
            session, contact.OperationResult.Value.Attack, now++).Success, Is.True);
        AcceptanceFinishCleanupAndEnd(controller, second, ref now);

        Assert.That(controller.ActivePlayer, Is.SameAs(first));
        Assert.That(controller.TurnNumber, Is.EqualTo(startTurn + 2));
        Assert.That(controller.RoundNumber, Is.EqualTo(startRound + 1));
        Assert.That(AcceptanceEnterAttack(controller, ref now), Is.SameAs(first));
        AssertGregAllowance(controller, first, 1, 0);
        AssertGregAllowance(controller, second, 1, 0);

        var newFlow = PrepareActualSpecialCard(controller, first, SpecialType.Flow);
        int thirdId = OpenLifecycleOwnReaction(controller, first, now++);
        Assert.That(thirdId, Is.GreaterThan(secondId));
        SelectScheduledSpecial(controller, thirdId, first, newFlow, now++);
        Assert.That(controller.CompleteAttackPhaseWithReactions(first.PlayerId, now++).Success,
            Is.True);
        AssertLifecycleDrained(controller, thirdId, ReactionWindowCloseReason.Resolved, 1);
        AssertGregAllowance(controller, first, 1, 1);
    }

    [Test]
    public void ReactionAcceptance_ForeignMatchCannotScheduleOnOwnedController()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var left = StartReactionAuthorityMatch(catalog);
        using var right = StartReactionAuthorityMatch(catalog);
        PlayerState leftOwner = EnterReactionAuthorityAttackPhase(left);
        PlayerState rightOwner = EnterReactionAuthorityAttackPhase(right);
        PrepareActualSpecialCard(left, leftOwner, SpecialType.Flow);
        var rightCard = PrepareActualSpecialCard(right, rightOwner, SpecialType.Flow);
        var foreignContext = new ReactionOpportunityContext(
            right.Match, rightOwner.PlayerId, SpecialActivationTiming.OwnTurnOpenPhase);

        Assert.That(left.ReactionScheduling.TrySchedule(foreignContext, 102d),
            Is.EqualTo(MatchCommandOutcome.InvalidContext));
        Assert.That(left.HasPendingReactionDecision, Is.False);
        Assert.That(right.HasPendingReactionDecision, Is.False);

        int rightId = OpenLifecycleOwnReaction(right, rightOwner);
        int leftId = OpenLifecycleOwnReaction(left, leftOwner);
        SelectScheduledSpecial(right, rightId, rightOwner, rightCard, 103d);
        Assert.That(right.ReactionScheduling.TryAdvanceAndConsume(104d), Is.True);
        AssertLifecycleDrained(right, rightId, ReactionWindowCloseReason.Resolved, 1);
        Assert.That(left.Reactions.CurrentWindowId, Is.EqualTo(leftId));
        Assert.That(left.Reactions.CurrentState, Is.EqualTo(ReactionWindowState.Available));
        AssertGregAllowance(left, leftOwner, 1, 0);
        Assert.That(left.Reactions.TryDecline(leftId, leftOwner.PlayerId, 103d), Is.True);
        Assert.That(left.ReactionScheduling.TryAdvanceAndConsume(104d), Is.True);
        AssertLifecycleDrained(left, leftId, ReactionWindowCloseReason.Declined, 0);
    }
}
