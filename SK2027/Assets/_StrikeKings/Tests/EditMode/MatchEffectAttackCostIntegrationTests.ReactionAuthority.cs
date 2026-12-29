using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private MatchController StartReactionAuthorityMatch(
        EffectCatalogTestFixture catalog)
    {
        MatchSettings baseline = CreateSettings(
            "Abraxas",
            "Bones",
            MatchMode.PlayerVsAI,
            123);

        var settings = new MatchSettings(
            baseline.Mode,
            baseline.InputScheme,
            baseline.Difficulty,
            baseline.Seed,
            baseline.CardDatabase,
            baseline.PlayerOneFighter,
            baseline.PlayerTwoFighter,
            baseline.ReactionClaimDurationSeconds,
            catalog.Catalog);

        var controller = MatchController.CreateReactionAware(settings);

        Assert.That(controller.InitializeMatch().Success, Is.True);
        Assert.That(controller.RequiresScheduledReactions, Is.True);

        return controller;
    }

    private static PlayerState EnterReactionAuthorityAttackPhase(
        MatchController controller)
    {
        PlayerState owner = controller.ActivePlayer;

        ClearSchedulingFixtureHandSpecials(controller);

        Assert.That(
            controller.ResolveBeginDrawWithReactions(
                owner.PlayerId, 100d).Success,
            Is.True);

        ClearSchedulingFixtureHandSpecials(controller);

        Assert.That(
            controller.CompleteEnergyPhaseWithReactions(
                owner.PlayerId, 101d).Success,
            Is.True);

        return owner;
    }

    [Test]
    public void ReactionAuthority_LegacyFactoryRemainsIndependent()
    {
        using var catalog = new EffectCatalogTestFixture();

        using var gameplay = StartReactionAuthorityMatch(catalog);
        using var legacy = StartFinisherCatalogMatch(catalog);

        Assert.That(gameplay.RequiresScheduledReactions, Is.True);
        Assert.That(legacy.RequiresScheduledReactions, Is.False);

        Assert.That(
            gameplay.ResolveBeginDraw(gameplay.ActivePlayer.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        // The preceding fixture suites keep their trusted raw path.
        BeginTurn(legacy);
        EnterAttackPhase(legacy);
    }

    [Test]
    public void ReactionAuthority_BeginDrawCannotSkipScheduledOpportunity()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);

        PlayerState owner = controller.ActivePlayer;

        ClearSchedulingFixtureHandSpecials(controller);

        PrepareActualSpecialCard(controller, owner, SpecialType.DeepBreath);

        int handBefore = owner.HandCount;
        int deckBefore = owner.DeckCount;

        var bypass = controller.ResolveBeginDraw(owner.PlayerId);

        Assert.That(bypass.Outcome, Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));
        Assert.That(owner.HandCount, Is.EqualTo(handBefore));
        Assert.That(owner.DeckCount, Is.EqualTo(deckBefore));

        var scheduled = controller.ResolveBeginDrawWithReactions(
            owner.PlayerId, 100d);

        Assert.That(scheduled.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int id = AssertScheduledDecision(controller, owner.PlayerId);

        Assert.That(
            controller.ResolveBeginDraw(owner.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        DeclineScheduledDecision(controller, id, owner.PlayerId, 101d);

        Assert.That(
            controller.ResolveBeginDrawWithReactions(
                owner.PlayerId, 102d).Success,
            Is.True);

        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(
            controller.ReactionScheduling.LastConsumedClosure.WindowId,
            Is.EqualTo(id));

        // A completed timed dispatch cannot authorize the next raw call.
        Assert.That(
            controller.CompleteEnergyPhase(owner.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));
    }

    [Test]
    public void ReactionAuthority_EnergyActionsShareOnePhaseOpportunity()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);

        PlayerState owner = controller.ActivePlayer;

        ClearSchedulingFixtureHandSpecials(controller);

        Assert.That(
            controller.ResolveBeginDrawWithReactions(
                owner.PlayerId, 100d).Success,
            Is.True);

        ClearSchedulingFixtureHandSpecials(controller);

        PrepareActualSpecialCard(controller, owner, SpecialType.DeepBreath);

        var energies = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType == CardType.Energy)
            .Take(2)
            .ToArray();

        Assert.That(energies.Length, Is.EqualTo(2));

        foreach (CardInstance card in energies)
        {
            Assert.That(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId, CardZone.DrawPile, CardZone.Hand),
                Is.True);
        }

        Assert.That(
            controller.ResolveEnergyPlacement(
                owner.PlayerId, energies[0].InstanceId).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        Assert.That(
            controller.CompleteEnergyPhase(owner.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        var placement = controller.ResolveEnergyPlacementWithReactions(
            owner.PlayerId, energies[0].InstanceId, 101d);

        Assert.That(placement.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int id = AssertScheduledDecision(controller, owner.PlayerId);

        DeclineScheduledDecision(controller, id, owner.PlayerId, 102d);

        Assert.That(
            controller.ResolveEnergyPlacementWithReactions(
                owner.PlayerId, energies[0].InstanceId, 103d).Success,
            Is.True);

        Assert.That(
            controller.ResolveEnergyPlacement(
                owner.PlayerId, energies[1].InstanceId).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        Assert.That(
            controller.ResolveEnergyPlacementWithReactions(
                owner.PlayerId, energies[1].InstanceId, 104d).Success,
            Is.True);

        Assert.That(
            controller.CompleteEnergyPhaseWithReactions(
                owner.PlayerId, 105d).Success,
            Is.True);

        Assert.That(
            controller.ReactionScheduling.LastConsumedClosure.WindowId,
            Is.EqualTo(id));
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [Test]
    public void ReactionAuthority_AllLiveAttackMutationsRequireTimedDispatch()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);

        PlayerState attacker = EnterReactionAuthorityAttackPhase(controller);
        PlayerState defender = GetFinisherDefender(controller);

        var block = PrepareActualSpecialCard(
            controller, defender, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);

        var sequence = PrepareDamageSequence(controller, attacker, 12);

        Assert.That(
            controller.DeclareAttackSequence(
                attacker.PlayerId, defender.PlayerId, sequence).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        Assert.That(
            controller.ZoneManager.GetZone(sequence.Selections[0].CardInstanceId),
            Is.EqualTo(CardZone.Hand));

        var declared = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d);

        Assert.That(declared.Success, Is.True);

        var session = declared.Session;

        Assert.That(
            controller.BeginAttackAttempt(session, 0).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));
        Assert.That(
            controller.InterruptAttackSequence(session, 0).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        var begun = controller.BeginAttackAttemptWithReactions(
            session, 0, 103d);

        Assert.That(begun.Success, Is.True);

        var execution = begun.OperationResult.Value.Execution;

        int durabilityBefore = defender.Durability.CurrentDurability;

        Assert.That(
            controller.ResolveAttackContact(session, execution).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));
        Assert.That(defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityBefore));

        var waiting = controller.ResolveAttackContactWithReactions(
            session, execution, 104d);

        Assert.That(waiting.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int id = AssertScheduledDecision(controller, defender.PlayerId);

        // Even a manually supplied defense modifier cannot
        // bypass the scheduled reaction authority.
        Assert.That(
            controller.ResolveAttackContact(
                session, execution, AttackDefenseReaction.PerfectBlock).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));
        Assert.That(defender.Durability.CurrentDurability,
            Is.EqualTo(durabilityBefore));

        SelectScheduledSpecial(controller, id, defender, block, 105d);

        var contact = controller.ResolveAttackContactWithReactions(
            session, execution, 106d);

        Assert.That(contact.Success, Is.True);

        var attack = contact.OperationResult.Value.Attack;

        Assert.That(attack.DurabilityLost, Is.EqualTo(7));

        Assert.That(
            controller.FinalizeAttackAttempt(session, attack).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        Assert.That(
            controller.FinalizeAttackAttemptWithReactions(
                session, attack, 107d).Success,
            Is.True);

        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
    }

    [Test]
    public void ReactionAuthority_NowOrNeverCannotBypassCommitment()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);

        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);

        var card = owner.GetCardsInZone(CardZone.Hand)
            .Concat(owner.GetCardsInZone(CardZone.DrawPile))
            .First(item => item.CardType == CardType.NowOrNever);

        if (controller.ZoneManager.GetZone(card.InstanceId) == CardZone.DrawPile)
        {
            Assert.That(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId,
                    CardZone.DrawPile,
                    CardZone.Hand),
                Is.True);
        }

        PrepareEnergy(controller, owner, 2);

        int energyBefore = owner.Energy.AvailableEnergy;

        var bypass = controller.PlayNowOrNever(owner.PlayerId, card.InstanceId);

        Assert.That(bypass.Outcome, Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));
        Assert.That(bypass.WasCommitted, Is.False);
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energyBefore));
        Assert.That(
            controller.ZoneManager.GetZone(card.InstanceId),
            Is.EqualTo(CardZone.Hand));

        var authorized = controller.PlayNowOrNeverWithReactions(
            owner.PlayerId, card.InstanceId, 102d);

        Assert.That(authorized.Success, Is.True);
        Assert.That(authorized.WasCommitted, Is.True);
        Assert.That(authorized.WasFinalized, Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
    }

    [Test]
    public void ReactionAuthority_TrustedInterruptionUsesTimedPath()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);

        PlayerState attacker = EnterReactionAuthorityAttackPhase(controller);
        PlayerState defender = GetFinisherDefender(controller);

        var sequence = PrepareDamageSequence(controller, attacker, 1, 1);

        var declaration = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d);

        Assert.That(declaration.Success, Is.True);

        var session = declaration.Session;

        Assert.That(
            controller.InterruptAttackSequence(session, 0).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        var interrupted = controller.InterruptAttackSequenceWithReactions(
            session, 0, 103d);

        Assert.That(interrupted.Success, Is.True);
        Assert.That(session.IsTerminal, Is.True);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ReactionAuthority_PassCleanupAndEndAllUseTimedProgression()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);

        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);

        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);

        Assert.That(
            controller.CompleteAttackPhase(owner.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        var pass = controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d);

        Assert.That(pass.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int attackId = AssertScheduledDecision(controller, owner.PlayerId);

        DeclineScheduledDecision(controller, attackId, owner.PlayerId, 103d);

        Assert.That(
            controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 104d).Success,
            Is.True);

        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));

        PrepareActualSpecialCard(controller, owner, SpecialType.DigDeep);

        Assert.That(
            controller.ResolveCleanupExchange(owner.PlayerId, null).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        var exchange = controller.ResolveCleanupExchangeWithReactions(
            owner.PlayerId, null, 105d);

        Assert.That(exchange.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int cleanupId = AssertScheduledDecision(controller, owner.PlayerId);

        Assert.That(cleanupId, Is.Not.EqualTo(attackId));

        DeclineScheduledDecision(controller, cleanupId, owner.PlayerId, 106d);

        Assert.That(
            controller.ResolveCleanupExchangeWithReactions(
                owner.PlayerId, null, 107d).Success,
            Is.True);

        int required = controller.GetRequiredCleanupDiscardCount(owner.PlayerId).Value;

        int[] discard = controller.GetEligibleMandatoryCleanupCards(owner.PlayerId)
            .Take(required)
            .Select(card => card.InstanceId)
            .ToArray();

        Assert.That(
            controller.ResolveMandatoryCleanup(owner.PlayerId, discard).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        Assert.That(
            controller.ResolveMandatoryCleanupWithReactions(
                owner.PlayerId, discard, 108d).Success,
            Is.True);

        Assert.That(
            controller.ReactionScheduling.LastConsumedClosure.WindowId,
            Is.EqualTo(cleanupId));

        int turnBefore = controller.TurnNumber;

        Assert.That(
            controller.CompleteEndPhase(owner.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        var ended = controller.CompleteEndPhaseWithReactions(owner.PlayerId, 109d);

        Assert.That(ended.Success, Is.True);
        Assert.That(ended.TurnAdvanced, Is.True);
        Assert.That(controller.TurnNumber, Is.EqualTo(turnBefore + 1));
        Assert.That(controller.HasPendingReactionDecision, Is.False);
    }

    [Test]
    public void ReactionAuthority_InvalidTimedActionCannotLeakPermit()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);

        PlayerState owner = controller.ActivePlayer;

        ClearSchedulingFixtureHandSpecials(controller);

        // The requested phase is incorrect. No permit is granted.
        var invalid = controller.CompleteEnergyPhaseWithReactions(
            owner.PlayerId, 100d);

        Assert.That(invalid.Outcome, Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(
            controller.ResolveBeginDraw(owner.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        Assert.That(
            controller.ResolveBeginDrawWithReactions(owner.PlayerId, 101d).Success,
            Is.True);

        // A registered Energy card outside the hand is rejected
        // by the timed wrapper without authorizing any raw action.
        CardInstance unavailableEnergy = owner.GetCardsInZone(CardZone.DrawPile)
            .First(card => card.CardType == CardType.Energy);

        var invalidPlacement = controller.ResolveEnergyPlacementWithReactions(
            owner.PlayerId, unavailableEnergy.InstanceId, 102d);

        Assert.That(
            invalidPlacement.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(
            controller.CompleteEnergyPhase(owner.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.ReactionAuthorityRequired));

        Assert.That(
            controller.CompleteEnergyPhaseWithReactions(owner.PlayerId, 103d).Success,
            Is.True);
    }
}
