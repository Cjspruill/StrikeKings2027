using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void SpecialAuthority_DirectCommitAndResolutionCannotSpendCard()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var definition = catalog.GetSpecial(SpecialType.Flow);

        var rejected = controller.SpecialCards.TryCommitOpenPhaseSpecial(
            owner.PlayerId, card.InstanceId,
            controller.TurnNumber, controller.RoundNumber,
            SpecialActivationTiming.OwnTurnOpenPhase);

        Assert.That(rejected.Outcome,
            Is.EqualTo(SpecialCardCommitmentOutcome.ReactionAuthorityRequired));
        Assert.That(
            controller.SpecialCards.TryResolveOpenPhaseSpecial(
                owner.PlayerId, card.InstanceId,
                controller.TurnNumber, controller.RoundNumber,
                SpecialActivationTiming.OwnTurnOpenPhase,
                definition).Outcome,
            Is.EqualTo(SpecialCardResolutionOutcome.CommitmentRejected));

        Assert.That(controller.ZoneManager.GetZone(card.InstanceId),
            Is.EqualTo(CardZone.Hand));
        AssertGregAllowance(controller, owner, 1, 0);
        Assert.That(owner.Effects.ActiveSpecial, Is.Null);
        Assert.That(controller.IsResolving, Is.False);

        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 102d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int id = AssertScheduledDecision(controller, owner.PlayerId);
        SelectScheduledSpecial(controller, id, owner, card, 103d);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(104d),
            Is.True);

        Assert.That(controller.ZoneManager.GetZone(card.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));
        AssertGregAllowance(controller, owner, 1, 1);
        Assert.That(owner.Effects.ActiveSpecial.Special, Is.EqualTo(SpecialType.Flow));
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void SpecialAuthority_NewResolversSharingMatchCannotBypass()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);

        var foreignEffects = new EffectResolver(controller.Match);
        var foreignCards = new SpecialCardResolver(foreignEffects);

        Assert.That(foreignCards.TryCommitOpenPhaseSpecial(
            owner.PlayerId, card.InstanceId,
            controller.TurnNumber, controller.RoundNumber,
            SpecialActivationTiming.OwnTurnOpenPhase).Outcome,
            Is.EqualTo(SpecialCardCommitmentOutcome.ReactionAuthorityRequired));

        Assert.That(foreignEffects.TryResolvePersistentEffect(
            owner.PlayerId, owner.PlayerId,
            catalog.GetSpecial(SpecialType.Flow),
            controller.TurnNumber, controller.RoundNumber).Outcome,
            Is.EqualTo(EffectResolutionOutcome.ReactionAuthorityRequired));

        Assert.That(controller.ZoneManager.GetZone(card.InstanceId),
            Is.EqualTo(CardZone.Hand));
        Assert.That(owner.Effects.ActiveSpecial, Is.Null);
        Assert.That(foreignCards.ActiveCommitment, Is.Null);
        AssertGregAllowance(controller, owner, 1, 0);
        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(SpecialType.Flow)]
    [TestCase(SpecialType.AdrenalineRush)]
    [TestCase(SpecialType.DigDeep)]
    [TestCase(SpecialType.FightOrFlight)]
    public void SpecialAuthority_RawEffectCannotActivate(SpecialType special)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, special);
        int id = owner.PlayerId;
        int turn = controller.TurnNumber;
        int round = controller.RoundNumber;
        int hand = owner.HandCount;
        int deck = owner.DeckCount;
        int discard = owner.DiscardCount;
        int durability = owner.Durability.CurrentDurability;
        int energy = owner.Energy.AvailableEnergy;
        EffectResolutionResult result;

        switch (special)
        {
            case SpecialType.AdrenalineRush:
                result = controller.Effects.TryResolveResourceEffect(
                    id, id, catalog.GetSpecial(special), turn, round);
                break;
            case SpecialType.DigDeep:
                result = controller.Effects.TryResolveDrawEffect(
                    id, id, catalog.GetSpecial(special), turn, round);
                break;
            case SpecialType.FightOrFlight:
                result = controller.Effects.TryResolveFlightEffect(
                    id, id, catalog.GetSpecial(special, FightOrFlightChoice.Flight),
                    turn, round);
                break;
            default:
                result = controller.Effects.TryResolvePersistentEffect(
                    id, id, catalog.GetSpecial(special), turn, round);
                break;
        }

        Assert.That(result.Outcome,
            Is.EqualTo(EffectResolutionOutcome.ReactionAuthorityRequired));
        Assert.That(owner.HandCount, Is.EqualTo(hand));
        Assert.That(owner.DeckCount, Is.EqualTo(deck));
        Assert.That(owner.DiscardCount, Is.EqualTo(discard));
        Assert.That(owner.Durability.CurrentDurability, Is.EqualTo(durability));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(owner.Effects.ActiveSpecial, Is.Null);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId),
            Is.EqualTo(CardZone.Hand));
        AssertGregAllowance(controller, owner, 1, 0);
    }

    [Test]
    public void SpecialAuthority_OnlyManagerCanCompleteStagedCommitment()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var definition = catalog.GetSpecial(SpecialType.Flow);

        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 102d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int id = AssertScheduledDecision(controller, owner.PlayerId);
        var manager = controller.Reactions;
        Assert.That(manager.TryClaim(id, owner.PlayerId, 103d), Is.True);
        var choice = manager.GetClaimedChoices(id, owner.PlayerId)
            .Single(offer => offer.CardInstanceId == card.InstanceId);

        var committed = manager.TryCommitSelection(id, owner.PlayerId, choice);
        Assert.That(committed.WasCommitted, Is.True);
        var commitment = committed.Commitment;

        Assert.That(controller.SpecialCards.TryExecuteCommittedSpecial(
            commitment, definition).Outcome,
            Is.EqualTo(SpecialCardExecutionOutcome.ReactionAuthorityRequired));
        Assert.That(controller.SpecialCards.TryFinalizeCommittedSpecial(
            commitment).Outcome,
            Is.EqualTo(SpecialCardFinalizationOutcome.ReactionAuthorityRequired));
        Assert.That(commitment.TryMarkUnexecutedEffectFailed(), Is.False);
        Assert.That(controller.Effects.TryResolvePersistentEffect(
            owner.PlayerId, owner.PlayerId, definition,
            controller.TurnNumber, controller.RoundNumber).Outcome,
            Is.EqualTo(EffectResolutionOutcome.ReactionAuthorityRequired));
        Assert.That(commitment.State, Is.EqualTo(SpecialCardCommitmentState.Committed));
        Assert.That(owner.Effects.ActiveSpecial, Is.Null);
        AssertGregAllowance(controller, owner, 1, 1);

        var completed = manager.TryCompleteSelection(id);
        Assert.That(completed.Success, Is.True);
        Assert.That(completed.WasFinalized, Is.True);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(104d),
            Is.True);
        Assert.That(owner.Effects.ActiveSpecial.Special, Is.EqualTo(SpecialType.Flow));
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));
        AssertGregAllowance(controller, owner, 1, 1);

        Assert.That(controller.SpecialCards.TryExecuteCommittedSpecial(
            commitment, definition).Outcome,
            Is.EqualTo(SpecialCardExecutionOutcome.ReactionAuthorityRequired));
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SpecialAuthority_UnscheduledManagerCannotOpen(bool useOwnedManager)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var manager = useOwnedManager
            ? controller.Reactions
            : new ReactionManager(controller);

        Assert.That(manager.OpenReaction(new ReactionOpportunityContext(
            controller.Match, owner.PlayerId,
            SpecialActivationTiming.OwnTurnOpenPhase), 102d),
            Is.EqualTo(ReactionOpenOutcome.InvalidContext));
        Assert.That(manager.CurrentWindowId, Is.Null);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId),
            Is.EqualTo(CardZone.Hand));
        AssertGregAllowance(controller, owner, 1, 0);
        Assert.That(owner.Effects.ActiveSpecial, Is.Null);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.IsResolving, Is.False);

        // Rejection does not consume the eligible opportunity.
        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 103d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int id = AssertScheduledDecision(controller, owner.PlayerId);
        SelectScheduledSpecial(controller, id, owner, card, 104d);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(105d),
            Is.True);
        AssertGregAllowance(controller, owner, 1, 1);
    }

    [Test]
    public void SpecialAuthority_ManagedDefenseWorksButRawDefenseDoesNot()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState attacker = EnterReactionAuthorityAttackPhase(controller);
        PlayerState defender = GetFinisherDefender(controller);
        var card = PrepareActualSpecialCard(controller, defender, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);
        var sequence = PrepareDamageSequence(controller, attacker, 12);

        var declared = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d);
        Assert.That(declared.Success, Is.True);
        var session = declared.Session;
        var begun = controller.BeginAttackAttemptWithReactions(session, 0, 103d);
        Assert.That(begun.Success, Is.True);
        var execution = begun.OperationResult.Value.Execution;

        Assert.That(controller.Effects.TryResolveDefenseEffect(
            defender.PlayerId, catalog.GetSpecial(SpecialType.Block),
            session, execution).Outcome,
            Is.EqualTo(EffectResolutionOutcome.ReactionAuthorityRequired));
        Assert.That(controller.SpecialCards.TryCommitLiveAttackSpecial(
            defender.PlayerId, card.InstanceId,
            controller.TurnNumber, controller.RoundNumber,
            SpecialActivationTiming.IncomingAttackBeforeDamage,
            session, 0, execution).Outcome,
            Is.EqualTo(SpecialCardCommitmentOutcome.ReactionAuthorityRequired));
        Assert.That(defender.Effects.ActiveSpecial, Is.Null);
        AssertGregAllowance(controller, defender, 1, 0);

        Assert.That(controller.ResolveAttackContactWithReactions(
            session, execution, 104d).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int id = AssertScheduledDecision(controller, defender.PlayerId);
        SelectScheduledSpecial(controller, id, defender, card, 105d);

        var contact = controller.ResolveAttackContactWithReactions(
            session, execution, 106d);
        Assert.That(contact.Success, Is.True);
        var attack = contact.OperationResult.Value.Attack;
        Assert.That(attack.DurabilityLost, Is.EqualTo(7));
        Assert.That(controller.FinalizeAttackAttemptWithReactions(
            session, attack, 107d).Success, Is.True);
        AssertGregAllowance(controller, defender, 1, 1);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void SpecialAuthority_ManagedDrawStillResolves()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.DigDeep);
        int handBefore = owner.HandCount;
        int deckBefore = owner.DeckCount;
        int discardBefore = owner.DiscardCount;

        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 102d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int id = AssertScheduledDecision(controller, owner.PlayerId);
        SelectScheduledSpecial(controller, id, owner, card, 103d);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(104d),
            Is.True);

        Assert.That(owner.HandCount, Is.EqualTo(handBefore + 2));
        Assert.That(owner.DeckCount, Is.EqualTo(deckBefore - 3));
        Assert.That(owner.DiscardCount, Is.EqualTo(discardBefore + 1));
        Assert.That(owner.Effects.ActiveSpecial, Is.Null);
        AssertGregAllowance(controller, owner, 1, 1);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void SpecialAuthority_ManagedResourceStillResolves()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        owner.Durability.ApplyDamage(15);
        int durabilityBefore = owner.Durability.CurrentDurability;
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.AdrenalineRush);

        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 102d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int id = AssertScheduledDecision(controller, owner.PlayerId);
        SelectScheduledSpecial(controller, id, owner, card, 103d);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(104d),
            Is.True);

        Assert.That(owner.Durability.CurrentDurability, Is.EqualTo(durabilityBefore + 10));
        Assert.That(owner.Effects.ActiveSpecial.Special, Is.EqualTo(SpecialType.AdrenalineRush));
        AssertGregAllowance(controller, owner, 1, 1);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void SpecialAuthority_ManagedFlightStillResolves()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var energy = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType == CardType.Energy).Take(2).ToArray();
        Assert.That(energy.Length, Is.EqualTo(2));
        foreach (var item in energy)
        {
            Assert.That(controller.ZoneManager.TryTransferCard(
                item.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);
        }
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.FightOrFlight);

        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 102d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int id = AssertScheduledDecision(controller, owner.PlayerId);
        var manager = controller.Reactions;
        Assert.That(manager.TryClaim(id, owner.PlayerId, 103d), Is.True);
        var choice = GetGregChoice(manager, id, owner, card, FightOrFlightChoice.Flight);
        Assert.That(manager.TrySelectReactionChoice(id, owner.PlayerId, choice).Success,
            Is.True);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(104d),
            Is.True);

        foreach (var item in energy)
        {
            Assert.That(controller.ZoneManager.GetZone(item.InstanceId), Is.EqualTo(CardZone.Hand));
        }
        Assert.That(owner.Effects.ActiveSpecial, Is.Null);
        AssertGregAllowance(controller, owner, 1, 1);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void SpecialAuthority_StrictMatchStillResolvesAutomaticFinisher()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState attacker = EnterReactionAuthorityAttackPhase(controller);
        PlayerState defender = GetFinisherDefender(controller);
        var sequence = PrepareFinisherSequence(controller, attacker, FinisherType.Staggered);

        double time = 102d;
        var declared = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, time++);
        Assert.That(declared.Success, Is.True);
        var session = declared.Session;

        for (int i = 0; i < 3; i++)
        {
            var begun = controller.BeginAttackAttemptWithReactions(session, i, time++);
            Assert.That(begun.Success, Is.True);
            var contact = controller.ResolveAttackContactWithReactions(
                session, begun.OperationResult.Value.Execution, time++);
            Assert.That(contact.Success, Is.True);
            Assert.That(controller.FinalizeAttackAttemptWithReactions(
                session, contact.OperationResult.Value.Attack, time++).Success,
                Is.True);
        }

        Assert.That(session.TryGetFinisherEffectResolution(2, out var recorded), Is.True);
        Assert.That(recorded.Success, Is.True);
        Assert.That(defender.Effects.ActiveFinisher.Finisher, Is.EqualTo(FinisherType.Staggered));
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void SpecialAuthority_LegacySpecialFixtureRemainsSupported()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);
        PlayerState owner = BeginTurn(controller);
        EnterAttackPhase(controller);

        PlayActualOpenSpecial(controller, catalog, owner, SpecialType.Flow);

        Assert.That(owner.Effects.ActiveSpecial.Special, Is.EqualTo(SpecialType.Flow));
        AssertGregAllowance(controller, owner, 1, 1);
    }
}
