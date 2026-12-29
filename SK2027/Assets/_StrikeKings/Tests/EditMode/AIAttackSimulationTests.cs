using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class AIAttackSimulationTests
{
    private static AIAttackProjectionCard Card(int accuracy = 0, int damage = 6,
        int cost = 0, AttackTier tier = AttackTier.Tier1, bool substitution = false)
        => new AIAttackProjectionCard(accuracy, damage, cost, tier, substitution: substitution);

    [TestCase(1, 6)]
    [TestCase(2, 36)]
    [TestCase(3, 216)]
    public void Depth_BoundsAttemptsAndNormalizesMass(int depth, int denominator)
    {
        var cards = new[] { Card(cost: 1), Card(cost: 1), Card(cost: 1) };
        var result = AIAttackSimulation.Evaluate(cards, 3, default, depth);
        Assert.That(result.CommittedCount, Is.EqualTo(3));
        Assert.That(result.EvaluatedDepth, Is.EqualTo(depth));
        Assert.That(result.TotalWeight, Is.EqualTo(denominator));
        Assert.That(result.Outcomes.Count, Is.EqualTo(1));
        Assert.That(result.Outcomes[0].Weight, Is.EqualTo(denominator));
        Assert.That(result.Projection.ExpectedDamage, Is.EqualTo(6m * depth));
        Assert.That(result.Projection.ExpectedAttempts, Is.EqualTo(depth));
        Assert.That(result.Projection.ExpectedEnergySpent, Is.EqualTo(depth));
        Assert.That(result.Outcomes[0].State.EnergyRemaining, Is.EqualTo(3 - depth));
        Assert.That(result.ExpectedUnexaminedCards, Is.EqualTo(3 - depth));
        Assert.That(result.ExpectedRejectedCards, Is.Zero);
        Assert.That(result.HorizonProbability, Is.EqualTo(depth == 3 ? 0m : 1m));
        Assert.That(result.Projection.CompletionProbability, Is.EqualTo(depth == 3 ? 1m : 0m));
        Assert.That(result.Outcomes[0].Stop, Is.EqualTo(depth == 3
            ? AIAttackSimulationStop.Completed : AIAttackSimulationStop.PlanningHorizon));
    }

    [Test]
    public void LargeConfiguredDepthClampsToActualSequence()
    {
        var result = AIAttackSimulation.Evaluate(new[] { Card(), Card() }, 0, default, int.MaxValue);
        Assert.That(result.EvaluatedDepth, Is.EqualTo(2));
        Assert.That(result.TotalWeight, Is.EqualTo(36));
        Assert.That(result.Projection.CompletionProbability, Is.EqualTo(1m));
    }

    [Test]
    public void TwoRolls_ExactConditionalMassByContactMask()
    {
        var result = AIAttackSimulation.Evaluate(new[]
        {
            Card(5), Card(5, tier: AttackTier.Tier2)
        }, 0, default, 2);
        var byMask = result.Outcomes.ToDictionary(x => x.State.ContactMask);
        Assert.That(byMask[3].Weight, Is.EqualTo(6));
        Assert.That(byMask[1].Weight, Is.EqualTo(6));
        Assert.That(byMask[2].Weight, Is.EqualTo(8));
        Assert.That(byMask[0].Weight, Is.EqualTo(16));
        Assert.That(byMask.Values.Sum(x => x.Weight), Is.EqualTo(36));
        Assert.That(result.Projection.ExpectedDamage, Is.EqualTo(13m / 3m));
        Assert.That(result.Projection.CompletionProbability, Is.EqualTo(1m));
    }

    [Test]
    public void ThreeRolls_AtMostEightLeavesAndExactMass()
    {
        var result = AIAttackSimulation.Evaluate(new[]
        {
            Card(5), Card(5, tier: AttackTier.Tier2), Card(5, tier: AttackTier.Tier3)
        }, 0, default, 3);
        Assert.That(result.Outcomes.Count, Is.EqualTo(8));
        Assert.That(result.Outcomes.Select(x => x.State.ContactMask).Distinct().Count(), Is.EqualTo(8));
        Assert.That(result.Outcomes.All(x => x.Weight > 0 && x.TotalWeight == 216), Is.True);
        Assert.That(result.Outcomes.Sum(x => x.Weight), Is.EqualTo(216));
        Assert.That(result.Projection.ExpectedAttempts, Is.EqualTo(3m));
    }

    [Test]
    public void EarlyRejection_NormalizesRemainingDiceAndSeparatesHorizon()
    {
        var cards = new[] { Card(5, cost: 1), Card(cost: 1), Card(cost: 1) };
        var profile = new AIAttackModifierProfile(FighterAbilityType.PreserveEnergyOnMiss);
        var result = AIAttackSimulation.Evaluate(cards, 1, profile, 2);
        var rejected = result.Outcomes.Single(x => x.Stop == AIAttackSimulationStop.InsufficientEnergy);
        var horizon = result.Outcomes.Single(x => x.Stop == AIAttackSimulationStop.PlanningHorizon);
        Assert.That(rejected.Weight, Is.EqualTo(12));
        Assert.That(horizon.Weight, Is.EqualTo(24));
        Assert.That(result.HorizonProbability, Is.EqualTo(2m / 3m));
        Assert.That(result.ExpectedUnexaminedCards, Is.EqualTo(2m / 3m));
        Assert.That(result.ExpectedRejectedCards, Is.EqualTo(2m / 3m));
        Assert.That(result.Projection.ExpectedAttempts, Is.EqualTo(5m / 3m));
        Assert.That(result.Projection.ExpectedEnergySpent, Is.EqualTo(1m));
        Assert.That(result.Projection.CompletionProbability, Is.Zero);
    }

    [Test]
    public void Substitution_RequiresOriginalFinalPositionNotHorizon()
    {
        var profile = new AIAttackModifierProfile(FighterAbilityType.AttackTierSubstitution);
        var result = AIAttackSimulation.Evaluate(new[]
        {
            Card(), Card(tier: AttackTier.Tier2, substitution: true), Card(tier: AttackTier.Tier3)
        }, 0, profile, 2);
        Assert.That(result.Outcomes.Single().Stop, Is.EqualTo(AIAttackSimulationStop.SubstitutionRejected));
        Assert.That(result.Outcomes.Single().State.Attempts, Is.EqualTo(1));
        Assert.That(result.ExpectedRejectedCards, Is.EqualTo(2m));
    }

    [Test]
    public void Substitution_BrokenChainStopsOnlyMissBranch()
    {
        var profile = new AIAttackModifierProfile(FighterAbilityType.AttackTierSubstitution);
        var result = AIAttackSimulation.Evaluate(new[]
        {
            Card(5), Card(tier: AttackTier.Tier2, substitution: true)
        }, 0, profile, 2);
        Assert.That(result.Outcomes.Single(x => x.Stop == AIAttackSimulationStop.Completed).Weight,
            Is.EqualTo(12));
        Assert.That(result.Outcomes.Single(x => x.Stop == AIAttackSimulationStop.SubstitutionRejected).Weight,
            Is.EqualTo(24));
        Assert.That(result.Projection.CompletionProbability, Is.EqualTo(1m / 3m));
    }

    [Test]
    public void SingleUseState_IsIndependentAcrossHitMissBranches()
    {
        var profile = new AIAttackModifierProfile(FighterAbilityType.None,
            SpecialType.AdrenalineRush, FinisherType.Staggered, specialUse: true, finisherUse: true);
        var result = AIAttackSimulation.Evaluate(new[] { Card(5, 7), Card() }, 0, profile, 1);
        var hit = result.Outcomes.Single(x => x.State.ContactMask == 1).State;
        var miss = result.Outcomes.Single(x => x.State.ContactMask == 0).State;
        Assert.That(hit.PreDefenseDamage, Is.EqualTo(6L));
        Assert.That(miss.PreDefenseDamage, Is.Zero);
        Assert.That(hit.StaggerRemaining, Is.False);
        Assert.That(miss.StaggerRemaining, Is.True);
        Assert.That(hit.DamageBonusRemaining, Is.False);
        Assert.That(miss.DamageBonusRemaining, Is.False);
        Assert.That(hit.ChainCanContinue, Is.True);
        Assert.That(miss.ChainCanContinue, Is.False);
    }

    [Test]
    public void AccuracyBonus_RemainsAfterBypassButNotAfterRoll()
    {
        var profile = new AIAttackModifierProfile(FighterAbilityType.None,
            SpecialType.Calculate, specialUse: true);
        var cards = new[] { Card(), Card(5), Card(5) };
        var shallow = AIAttackSimulation.Evaluate(cards, 0, profile, 1);
        var deeper = AIAttackSimulation.Evaluate(cards, 0, profile, 2);
        Assert.That(shallow.Outcomes.Single().State.RollBonusRemaining, Is.True);
        Assert.That(deeper.Outcomes.All(x => !x.State.RollBonusRemaining), Is.True);
        Assert.That(deeper.Outcomes.Count, Is.EqualTo(2));
    }

    [Test]
    public void OutcomeCollectionAndInputAreDetached()
    {
        var cards = new List<AIAttackProjectionCard> { Card(5), Card() };
        var result = AIAttackSimulation.Evaluate(cards, 0, default, 2);
        var repeat = AIAttackSimulation.Evaluate(cards, 0, default, 2);
        Assert.That(repeat.Outcomes.Select(x => x.Weight), Is.EqualTo(result.Outcomes.Select(x => x.Weight)));
        Assert.That(repeat.Outcomes.Select(x => x.State.ContactMask),
            Is.EqualTo(result.Outcomes.Select(x => x.State.ContactMask)));
        Assert.That(repeat.Projection.ExpectedDamage, Is.EqualTo(result.Projection.ExpectedDamage));
        cards.Clear();
        Assert.That(result.CommittedCount, Is.EqualTo(2));
        Assert.That(result.Outcomes.Count, Is.EqualTo(2));
        Assert.Throws<NotSupportedException>(() =>
            ((IList<AIAttackSimulationOutcome>)result.Outcomes).Clear());
    }

    [Test]
    public void FullSimulation_MatchesLegacyProjectionAPI()
    {
        var profile = new AIAttackModifierProfile(FighterAbilityType.PreserveEnergyOnMiss,
            SpecialType.Calculate, FinisherType.Staggered, specialUse: true, finisherUse: true);
        var cards = new[] { Card(5, cost: 1), Card(5, cost: 1, tier: AttackTier.Tier2) };
        var projection = AIAttackModifierProjection.Evaluate(cards, 1, profile);
        var simulation = AIAttackSimulation.Evaluate(cards, 1, profile, 3);
        Assert.That(simulation.Projection.ExpectedDamage, Is.EqualTo(projection.ExpectedDamage));
        Assert.That(simulation.Projection.ExpectedAttempts, Is.EqualTo(projection.ExpectedAttempts));
        Assert.That(simulation.Projection.ExpectedEnergySpent, Is.EqualTo(projection.ExpectedEnergySpent));
        Assert.That(simulation.Projection.CompletionProbability, Is.EqualTo(projection.CompletionProbability));
    }

    [Test]
    public void MaximumCardDamageAndEnergy_DoNotOverflow()
    {
        var cards = new[] { Card(damage: int.MaxValue), Card(damage: int.MaxValue),
            Card(damage: int.MaxValue, cost: int.MaxValue) };
        var result = AIAttackSimulation.Evaluate(cards, int.MaxValue, default, 3);
        Assert.That(result.Projection.ExpectedDamage, Is.EqualTo(3m * int.MaxValue));
        Assert.That(result.Projection.ExpectedEnergySpent, Is.EqualTo((decimal)int.MaxValue));
    }

    [Test]
    public void InvalidInputsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => AIAttackSimulation.Evaluate(null, 0, default, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackSimulation.Evaluate(new[] { Card() }, 0, default, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackSimulation.Evaluate(new[] { Card() }, -1, default, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackSimulation.Evaluate(Array.Empty<AIAttackProjectionCard>(), 0, default, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackSimulation.Evaluate(new[] { Card(), Card(), Card(), Card() }, 0, default, 4));
    }
}
