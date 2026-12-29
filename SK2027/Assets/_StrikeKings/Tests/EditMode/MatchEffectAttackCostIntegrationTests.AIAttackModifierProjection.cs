using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void AIAttackPlanner_CopiesAndUsesApplicableFlowWithoutMutatingMatch()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: AIDifficulty.Hard);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, sequence.Selections[0].CardInstanceId, AttackTier.Tier1, 1);
        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.ClaimReaction, 103d);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.SelectReactionChoice, 104d);
        Assert.That(processor.RefreshDecision(105d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var liveEffect = owner.Effects.ActiveSpecial;
        var effect = snapshot.Self.ActiveSpecial;
        Assert.That(effect.Special, Is.EqualTo(SpecialType.Flow));
        Assert.That(effect.IsActive, Is.EqualTo(liveEffect.IsActive));
        Assert.That(effect.BoundTurnNumber, Is.EqualTo(liveEffect.BoundTurnNumber));
        Assert.That(effect.HasRemainingSingleUse, Is.EqualTo(liveEffect.HasRemainingSingleUse));
        Assert.That(AIAttackModifierProfile.IsApplicable(effect,
            snapshot.Context.TurnNumber, snapshot.Context.RoundNumber), Is.True);
        Assert.That(AIAttackModifierProfile.IsApplicable(effect,
            snapshot.Context.TurnNumber + 1, snapshot.Context.RoundNumber), Is.False);

        int energy = owner.Energy.AvailableEnergy;
        int[] hand = GetHandIds(owner);
        int[] deck = GetOrderedDeckIds(owner);
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
        var result = AIAttackPlanner.Evaluate(snapshot, profile);
        Assert.That(result.Count, Is.GreaterThan(0));
        foreach (var estimate in result)
        {
            var card = snapshot.FindOwnCard(estimate.Command.AttackSequence.Selections[0].CardInstanceId);
            var modifiers = ModifierResolver.EvaluateAttackModifiers(owner.Effects,
                snapshot.Context.TurnNumber, snapshot.Context.RoundNumber);
            var cost = AttackEnergyCostEvaluator.Evaluate(card.PrintedEnergyCost.Value, energy,
                owner.AbilityResolver.GetOrdinaryAttackEnergyCostModifier(), modifiers.EnergyCostModifier);
            Assert.That(estimate.ExpectedEnergySpent, Is.EqualTo(cost.EffectiveCost));
            Assert.That(estimate.CompletionProbability, Is.EqualTo(1m));
        }
        var repeated = AIAttackPlanner.Evaluate(snapshot, profile);
        Assert.That(repeated.Select(x => x.ExpectedModifiedDamage),
            Is.EqualTo(result.Select(x => x.ExpectedModifiedDamage)));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(GetHandIds(owner), Is.EqualTo(hand));
        Assert.That(GetOrderedDeckIds(owner), Is.EqualTo(deck));
        Assert.That(owner.Effects.ActiveSpecial, Is.SameAs(liveEffect));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }
}
