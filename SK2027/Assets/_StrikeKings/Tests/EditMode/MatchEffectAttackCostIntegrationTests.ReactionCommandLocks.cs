using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static int OpenControllerOwnedReaction(
        MatchController controller,
        ReactionOpportunityContext context)
    {
        var manager = controller.Reactions;

        manager.OpenReaction(context, 100d);

        Assert.That(
            manager.CurrentState,
            Is.EqualTo(ReactionWindowState.Available));

        Assert.That(controller.HasPendingReactionDecision, Is.True);

        return (int)manager.CurrentWindowId;
    }

    private static void DeclineAndConsumeControllerReaction(
        MatchController controller,
        int id,
        int playerId)
    {
        var manager = controller.Reactions;

        Assert.That(
            manager.TryDecline(id, playerId, 101d),
            Is.True);

        Assert.That(controller.HasPendingReactionDecision, Is.True);

        Assert.That(manager.TryConsumeClosure(id, out _), Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
    }

    [Test]
    public void ControllerReactionAuthority_IsStableAndMatchScoped()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var first = StartFinisherCatalogMatch(catalog);
        using var second = StartFinisherCatalogMatch(catalog);

        Assert.That(first.Reactions, Is.SameAs(first.Reactions));
        Assert.That(first.Reactions, Is.Not.SameAs(second.Reactions));
        Assert.That(first.Reactions.Match, Is.SameAs(first.Match));
        Assert.That(second.Reactions.Match, Is.SameAs(second.Match));

        Assert.That(first.HasPendingReactionDecision, Is.False);
        Assert.That(second.HasPendingReactionDecision, Is.False);
    }

    [Test]
    public void ControllerReaction_BeginDrawWaitsForConsumedClosure()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState owner = controller.ActivePlayer;

        PrepareActualSpecialCard(
            controller, owner, SpecialType.DeepBreath);

        Assert.That(controller.CanResolveBeginDraw(owner.PlayerId), Is.True);

        int id = OpenControllerOwnedReaction(
            controller,
            new ReactionOpportunityContext(
                controller.Match,
                owner.PlayerId,
                SpecialActivationTiming.OwnTurnOpenPhase));

        Assert.That(controller.CanResolveBeginDraw(owner.PlayerId), Is.False);
        Assert.That(
            controller.ResolveBeginDraw(owner.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        Assert.That(
            controller.Reactions.TryDecline(
                id, owner.PlayerId, 101d),
            Is.True);

        // Closed is not the same as consumed.
        Assert.That(controller.HasPendingReactionDecision, Is.True);
        Assert.That(
            controller.ResolveBeginDraw(owner.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        Assert.That(
            controller.Reactions.TryConsumeClosure(id, out _),
            Is.True);

        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.CanResolveBeginDraw(owner.PlayerId), Is.True);

        BeginTurn(controller);
    }

    [Test]
    public void ControllerReaction_EnergyPlacementWaitsForDecision()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState owner = BeginTurn(controller);

        PrepareActualSpecialCard(
            controller, owner, SpecialType.DeepBreath);

        CardInstance energy = owner.GetCardsInZone(CardZone.DrawPile)
            .First(card => card.CardType == CardType.Energy);

        Assert.That(
            controller.ZoneManager.TryTransferCard(
                energy.InstanceId, CardZone.DrawPile, CardZone.Hand),
            Is.True);

        Assert.That(
            controller.CanPlaceEnergy(owner.PlayerId, energy.InstanceId),
            Is.True);

        int id = OpenControllerOwnedReaction(
            controller,
            new ReactionOpportunityContext(
                controller.Match,
                owner.PlayerId,
                SpecialActivationTiming.OwnTurnOpenPhase));

        Assert.That(
            controller.GetEligibleEnergyCards(owner.PlayerId),
            Is.Empty);
        Assert.That(
            controller.CanPlaceEnergy(owner.PlayerId, energy.InstanceId),
            Is.False);
        Assert.That(
            controller.ResolveEnergyPlacement(
                owner.PlayerId, energy.InstanceId).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        Assert.That(controller.CanCompleteEnergyPhase(owner.PlayerId), Is.False);
        Assert.That(
            controller.CompleteEnergyPhase(owner.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        DeclineAndConsumeControllerReaction(controller, id, owner.PlayerId);

        Assert.That(
            controller.ResolveEnergyPlacement(
                owner.PlayerId, energy.InstanceId).Success,
            Is.True);
        Assert.That(
            controller.CompleteEnergyPhase(owner.PlayerId).Success,
            Is.True);
    }

    [Test]
    public void ControllerReaction_OpenAttackPhaseBlocksDeclarationAndNowOrNever()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        var special = PrepareActualSpecialCard(
            controller, attacker, SpecialType.Flow);

        var sequence = PrepareDamageSequence(controller, attacker, 12);

        var nowOrNever = attacker.GetCardsInZone(CardZone.Hand)
            .Concat(attacker.GetCardsInZone(CardZone.DrawPile))
            .First(card => card.CardType == CardType.NowOrNever);

        if (controller.ZoneManager.GetZone(nowOrNever.InstanceId) ==
            CardZone.DrawPile)
        {
            Assert.That(
                controller.ZoneManager.TryTransferCard(
                    nowOrNever.InstanceId, CardZone.DrawPile, CardZone.Hand),
                Is.True);
        }

        PrepareEnergy(controller, attacker, 2);
        EnterAttackPhase(controller);

        Assert.That(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId, defender.PlayerId, sequence),
            Is.True);

        int energyBefore = attacker.Energy.AvailableEnergy;

        int id = OpenControllerOwnedReaction(
            controller,
            new ReactionOpportunityContext(
                controller.Match,
                attacker.PlayerId,
                SpecialActivationTiming.OwnTurnOpenPhase));

        Assert.That(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId, defender.PlayerId, sequence),
            Is.False);
        Assert.That(
            controller.DeclareAttackSequence(
                attacker.PlayerId, defender.PlayerId, sequence).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        Assert.That(
            controller.CanDeclareNowOrNever(
                attacker.PlayerId, nowOrNever.InstanceId),
            Is.False);
        Assert.That(
            controller.PlayNowOrNever(
                attacker.PlayerId, nowOrNever.InstanceId).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        Assert.That(controller.CanCompleteAttackPhase(attacker.PlayerId), Is.False);
        Assert.That(
            controller.CompleteAttackPhase(attacker.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(energyBefore));
        Assert.That(
            controller.ZoneManager.GetZone(nowOrNever.InstanceId),
            Is.EqualTo(CardZone.Hand));

        var manager = controller.Reactions;

        Assert.That(manager.TryClaim(id, attacker.PlayerId, 101d), Is.True);

        var choice = manager.GetClaimedChoices(id, attacker.PlayerId)
            .Single(offer => offer.CardInstanceId == special.InstanceId);

        var result = manager.TrySelectReactionChoice(
            id, attacker.PlayerId, choice);

        Assert.That(result.WasFinalized, Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.True);
        Assert.That(
            controller.DeclareAttackSequence(
                attacker.PlayerId, defender.PlayerId, sequence).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        Assert.That(manager.TryConsumeClosure(id, out var closure), Is.True);
        Assert.That(closure.CommittedSpecialCount, Is.EqualTo(1));
        Assert.That(controller.HasPendingReactionDecision, Is.False);

        var session = Declare(controller, sequence);
        var execution = BeginAttempt(controller, session, 0);
        FinishAttempt(controller, session, execution);
    }

    [Test]
    public void ControllerReaction_BeforeAttemptPausesAttackAndInterruption()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);

        PrepareActualSpecialCard(
            controller, attacker, SpecialType.Calculate,
            SpecialTrigger.OwnTurn | SpecialTrigger.BeforeAttackResolution);

        var sequence = PrepareDamageSequence(controller, attacker, 12);

        EnterAttackPhase(controller);

        var session = Declare(controller, sequence);

        int id = OpenControllerOwnedReaction(
            controller,
            new ReactionOpportunityContext(
                controller.Match,
                attacker.PlayerId,
                SpecialActivationTiming.BeforeOwnAttackAttempt,
                session, 0));

        Assert.That(
            controller.BeginAttackAttempt(session, 0).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(
            controller.InterruptAttackSequence(session, 0).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(session.State, Is.EqualTo(AttackChainResolutionState.Ready));

        DeclineAndConsumeControllerReaction(controller, id, attacker.PlayerId);

        var execution = BeginAttempt(controller, session, 0);
        FinishAttempt(controller, session, execution);

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ControllerReaction_BeforeDamageWaitsAndAppliesDefense()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        var card = PrepareActualSpecialCard(
            controller, defender, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);

        var sequence = PrepareDamageSequence(controller, attacker, 12);
        EnterAttackPhase(controller);

        var session = Declare(controller, sequence);
        var execution = BeginAttempt(controller, session, 0);

        int id = OpenControllerOwnedReaction(
            controller,
            new ReactionOpportunityContext(
                controller.Match,
                defender.PlayerId,
                SpecialActivationTiming.IncomingAttackBeforeDamage,
                session, 0, execution));

        int durabilityBefore = defender.Durability.CurrentDurability;

        Assert.That(
            controller.ResolveAttackContact(session, execution).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durabilityBefore));

        var manager = controller.Reactions;

        Assert.That(manager.TryClaim(id, defender.PlayerId, 101d), Is.True);

        var choice = manager.GetClaimedChoices(id, defender.PlayerId)
            .Single(offer => offer.CardInstanceId == card.InstanceId);

        var selected = manager.TrySelectReactionChoice(id, defender.PlayerId, choice);

        Assert.That(selected.Success, Is.True);
        Assert.That(controller.IsResolving, Is.True);

        Assert.That(
            controller.ResolveAttackContact(session, execution).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        Assert.That(manager.TryConsumeClosure(id, out var closure), Is.True);
        Assert.That(closure.CommittedSpecialCount, Is.EqualTo(1));
        Assert.That(controller.HasPendingReactionDecision, Is.False);

        var attack = ResolveDamageAttack(controller, session, execution);
        FinalizeDamageAttack(controller, session, attack);

        Assert.That(attack.IsContact, Is.True);
        Assert.That(attack.DurabilityLost, Is.EqualTo(7));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ControllerReaction_AfterDamageWaitsBeforeFinalization()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        PrepareActualSpecialCard(
            controller, defender, SpecialType.AdrenalineRush,
            SpecialTrigger.AfterDamage | SpecialTrigger.AfterAttackResolution);

        var sequence = PrepareDamageSequence(controller, attacker, 12);
        EnterAttackPhase(controller);

        var session = Declare(controller, sequence);
        var execution = BeginAttempt(controller, session, 0);
        var attack = ResolveDamageAttack(controller, session, execution);

        int id = OpenControllerOwnedReaction(
            controller,
            new ReactionOpportunityContext(
                controller.Match,
                defender.PlayerId,
                SpecialActivationTiming.AfterIncomingAttackDamage,
                session, 0, execution, attack));

        Assert.That(
            controller.FinalizeAttackAttempt(session, attack).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.AwaitingFinalization));

        DeclineAndConsumeControllerReaction(controller, id, defender.PlayerId);

        FinalizeDamageAttack(controller, session, attack);

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ControllerReaction_NoEligibleOffersDoesNotLockProgression()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);

        var sequence = PrepareDamageSequence(controller, attacker, 12);
        EnterAttackPhase(controller);

        controller.Reactions.OpenReaction(
            new ReactionOpportunityContext(
                controller.Match,
                attacker.PlayerId,
                SpecialActivationTiming.OwnTurnOpenPhase),
            100d);

        Assert.That(controller.HasPendingReactionDecision, Is.False);

        var session = Declare(controller, sequence);
        var execution = BeginAttempt(controller, session, 0);
        FinishAttempt(controller, session, execution);

        Assert.That(controller.IsResolving, Is.False);
    }
}
