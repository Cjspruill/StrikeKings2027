using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Presentation;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase("Abraxas", 3L)]
    [TestCase("Titan", 5L)]
    public void CompositionProjection_UsesFrozenGuaranteedFighterCost(string fighter, long expected)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(
     catalog, first: fighter, second: fighter);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1, AttackTier.Tier3);
        int a = sequence.Selections[0].CardInstanceId;
        int b = sequence.Selections[1].CardInstanceId;
        ConfigureEnumerationAttack(controller, a, AttackTier.Tier1, 1);
        ConfigureEnumerationAttack(controller, b, AttackTier.Tier3, 2);
        PrepareEnergy(controller, owner, 5);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        int physical = owner.Energy.AvailableEnergy;
        var composition = AttackCompositionCatalog.FromDecision(snapshot);
        Assert.That(composition, Is.Not.Null);
        var chosen = composition.Resolve(new[] { b, a });
        Assert.That(chosen, Is.Not.Null);
        Assert.That(chosen.RequiredEnergy, Is.EqualTo(expected));
        Assert.That(chosen.Selections.Select(s => s.CardInstanceId), Is.EqualTo(new[] { a,b }));
        Assert.That(snapshot.LegalActions.Commands[chosen.ActionIndex].AttackSequence.Selections,
            Is.EqualTo(chosen.Selections));
        Assert.That(composition.AvailableEnergy, Is.EqualTo(physical));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(physical));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void CompositionProjection_ThreeEnergyRejectsSecondTwoCostWhileAllowingOneCost()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        int a = sequence.Selections[0].CardInstanceId;
        int b = sequence.Selections[1].CardInstanceId;
        int c = sequence.Selections[2].CardInstanceId;
        ConfigureEnumerationAttack(controller, a, AttackTier.Tier1, 2);
        ConfigureEnumerationAttack(controller, b, AttackTier.Tier2, 2);
        ConfigureEnumerationAttack(controller, c, AttackTier.Tier3, 1);
        PrepareEnergy(controller, owner, 3);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var source = CaptureParticipantDecision(processor, owner.PlayerId);
        var draft = new AttackCompositionDraft(AttackCompositionCatalog.FromDecision(source));
        Assert.That(draft.PlacedEnergy, Is.EqualTo(3));
        Assert.That(draft.TryAdd(a), Is.True);
        Assert.That(draft.RunningEnergy, Is.EqualTo(1));
        var prior = draft.Current;
        Assert.That(draft.NextCardIds, Has.No.Member(b));
        Assert.That(draft.TryAdd(b), Is.False);
        Assert.That(draft.Current, Is.SameAs(prior));
        Assert.That(draft.TryAdd(c), Is.True);
        Assert.That(draft.RunningEnergy, Is.Zero);
        Assert.That(draft.ReservedEnergy, Is.EqualTo(3));
        Assert.That(draft.TryRemove(a), Is.True);
        Assert.That(draft.RunningEnergy, Is.EqualTo(2));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(3));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void CompositionProjection_FlowDiscountAndConcealedReactionIsolation()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1);
        int id = sequence.Selections[0].CardInstanceId;
        ConfigureRankingAttack(controller, id, AttackTier.Tier1, 0, 10, 1);
        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var reaction = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(AttackCompositionCatalog.FromDecision(reaction), Is.Null);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.ClaimReaction, 103d);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.SelectReactionChoice, 104d);
        Assert.That(processor.RefreshDecision(105d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        int physical = owner.Energy.AvailableEnergy;
        var composition = AttackCompositionCatalog.FromDecision(snapshot);
        Assert.That(composition, Is.Not.Null);
        var chosen = composition.Resolve(new[] { id });
        Assert.That(chosen, Is.Not.Null);
        Assert.That(chosen.RequiredEnergy, Is.Zero);
        Assert.That(composition.AvailableEnergy, Is.EqualTo(physical));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(physical));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }
}
