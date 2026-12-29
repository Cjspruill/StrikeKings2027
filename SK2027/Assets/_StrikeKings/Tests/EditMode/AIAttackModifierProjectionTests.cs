using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class AIAttackModifierProjectionTests
{
    private static AIAttackProjectionCard Card(int accuracy = 0, int damage = 6,
        int cost = 0, AttackTier tier = AttackTier.Tier1,
        bool kick = false, bool substitution = false)
        => new AIAttackProjectionCard(accuracy, damage, cost, tier, kick, substitution);

    private static AIAttackProjection Project(AIAttackModifierProfile profile,
        int energy, params AIAttackProjectionCard[] cards)
        => AIAttackModifierProjection.Evaluate(cards, energy, profile);

    private static void Check(decimal actual, decimal expected)
        => Assert.That(actual, Is.EqualTo(expected).Within(0.0000000001m));

    [Test]
    public void TitanAndFlow_ComposeDamageAndCost()
    {
        var result = Project(new AIAttackModifierProfile(
            FighterAbilityType.IncreasedDamageAndCost, SpecialType.Flow), 2,
            Card(damage: 7, cost: 2), Card(damage: 7, cost: 2));
        Check(result.ExpectedDamage, 12m);
        Check(result.ExpectedEnergySpent, 2m);
        Check(result.ExpectedAttempts, 1m);
        Check(result.CompletionProbability, 0m);
    }

    [Test]
    public void Flow_CostFloorsAtZero()
    {
        var result = Project(new AIAttackModifierProfile(FighterAbilityType.None,
            SpecialType.Flow), 0, Card(), Card(cost: 1));
        Check(result.ExpectedDamage, 12m);
        Check(result.ExpectedEnergySpent, 0m);
        Check(result.CompletionProbability, 1m);
    }

    [TestCase(true, 3)]
    [TestCase(false, 2)]
    public void Gigatross_AddsRollBonusOnlyToKick(bool kick, int expected)
    {
        var result = Project(new AIAttackModifierProfile(
            FighterAbilityType.IncreasedKickAccuracy), 0, Card(5, kick: kick));
        Check(result.ExpectedDamage, expected);
    }

    [Test]
    public void Neteru_MissPreservesEnergyAndEnablesLaterAttempt()
    {
        var result = Project(new AIAttackModifierProfile(
            FighterAbilityType.PreserveEnergyOnMiss), 1,
            Card(5, cost: 1), Card(cost: 1, tier: AttackTier.Tier2));
        Check(result.ExpectedDamage, 6m);
        Check(result.ExpectedEnergySpent, 1m);
        Check(result.ExpectedAttempts, 5m / 3m);
        Check(result.CompletionProbability, 2m / 3m);
    }

    [Test]
    public void Neteru_MustAffordEvenAnUncertainAttack()
    {
        var result = Project(new AIAttackModifierProfile(
            FighterAbilityType.PreserveEnergyOnMiss), 0, Card(5, cost: 1));
        Check(result.ExpectedAttempts, 0m);
        Check(result.ExpectedEnergySpent, 0m);
        Check(result.CompletionProbability, 0m);
    }

    [Test]
    public void NormalMissStillPaysAndCanExhaustEnergy()
    {
        var result = Project(default, 1, Card(5, cost: 1), Card(cost: 1));
        Check(result.ExpectedDamage, 2m);
        Check(result.ExpectedEnergySpent, 1m);
        Check(result.ExpectedAttempts, 1m);
        Check(result.CompletionProbability, 0m);
    }

    [Test]
    public void MissedChainCannotReopenAfterIndependentContact()
    {
        var result = Project(default, 0, Card(5, 0),
            Card(0, 0, tier: AttackTier.Tier2), Card(5, tier: AttackTier.Tier3));
        // Third link is available only when the first attack contacted.
        Check(result.ExpectedDamage, 7m / 3m);
        Check(result.ExpectedAttempts, 3m);
        Check(result.CompletionProbability, 1m);
    }

    [Test]
    public void TierMismatchClosesChainPermanently()
    {
        var result = Project(default, 0, Card(0, 0, tier: AttackTier.Tier2),
            Card(0, 0, tier: AttackTier.Tier2), Card(5, tier: AttackTier.Tier3));
        Check(result.ExpectedDamage, 2m);
    }

    [TestCase(FinisherType.None, 3)]
    [TestCase(FinisherType.Stunned, 2)]
    public void BurnOutPermitsAnyLinkUnlessStunned(FinisherType finisher, int expected)
    {
        var result = Project(new AIAttackModifierProfile(FighterAbilityType.None,
            SpecialType.BurnOut, finisher), 0, Card(0, 0), Card(5));
        Check(result.ExpectedDamage, expected);
    }

    [Test]
    public void RockedClampsButDoesNotRemoveInherentZeroBypass()
    {
        var profile = new AIAttackModifierProfile(FighterAbilityType.None,
            finisher: FinisherType.Rocked);
        Check(Project(profile, 0, Card(0)).ExpectedDamage, 6m);
        Check(Project(profile, 0, Card(5)).ExpectedDamage, 2m);
        Check(Project(profile, 0, Card(3)).ExpectedDamage, 3m);
    }

    [TestCase(SpecialType.Calculate)]
    [TestCase(SpecialType.SideStep)]
    public void RollBonusSurvivesBypassAndIsConsumedByFirstRoll(SpecialType special)
    {
        var result = Project(new AIAttackModifierProfile(FighterAbilityType.None,
            special, specialUse: true), 0, Card(0, 0), Card(5), Card(5));
        Check(result.ExpectedDamage, 5m);
    }

    [Test]
    public void ConsumedRollBonusIsNotReapplied()
    {
        var result = Project(new AIAttackModifierProfile(FighterAbilityType.None,
            SpecialType.Calculate), 0, Card(5));
        Check(result.ExpectedDamage, 2m);
    }

    [Test]
    public void KickAndCalculateStackAsRollModifiers()
    {
        var result = Project(new AIAttackModifierProfile(
            FighterAbilityType.IncreasedKickAccuracy, SpecialType.Calculate,
            specialUse: true), 0, Card(5, kick: true));
        Check(result.ExpectedDamage, 4m);
    }

    [TestCase(SpecialType.AdrenalineRush, FightOrFlightChoice.None)]
    [TestCase(SpecialType.FightOrFlight, FightOrFlightChoice.Fight)]
    public void DamageBonusConsumedOnAttemptEvenIfItMisses(SpecialType special,
        FightOrFlightChoice choice)
    {
        var result = Project(new AIAttackModifierProfile(FighterAbilityType.None,
            special, choice: choice, specialUse: true), 0, Card(5), Card());
        Check(result.ExpectedDamage, 29m / 3m);
    }

    [Test]
    public void FlightDoesNotGrantDamageBonus()
    {
        var result = Project(new AIAttackModifierProfile(FighterAbilityType.None,
            SpecialType.FightOrFlight, choice: FightOrFlightChoice.Flight, specialUse: true),
            0, Card());
        Check(result.ExpectedDamage, 6m);
    }

    [Test]
    public void StaggerPersistsOnMissAndHalvesOnlyFirstContact()
    {
        var result = Project(new AIAttackModifierProfile(FighterAbilityType.None,
            finisher: FinisherType.Staggered, finisherUse: true), 0,
            Card(5), Card(), Card());
        Check(result.ExpectedDamage, 11m);
    }

    [Test]
    public void FlatBonusesBeforeStaggerAndMinimumOne()
    {
        var profile = new AIAttackModifierProfile(FighterAbilityType.IncreasedDamageAndCost,
            SpecialType.AdrenalineRush, FinisherType.Staggered, specialUse: true, finisherUse: true);
        Check(Project(profile, 1, Card(damage: 3)).ExpectedDamage, 6m);
        Check(Project(new AIAttackModifierProfile(FighterAbilityType.None,
            finisher: FinisherType.Staggered, finisherUse: true), 0, Card(damage: 1)).ExpectedDamage, 1m);
    }

    [Test]
    public void CreatureSubstitutionRequiresSurvivingFinalLink()
    {
        var result = Project(new AIAttackModifierProfile(FighterAbilityType.AttackTierSubstitution),
            0, Card(5, 0), Card(0, tier: AttackTier.Tier2, substitution: true));
        Check(result.ExpectedDamage, 2m);
        Check(result.ExpectedAttempts, 4m / 3m);
        Check(result.CompletionProbability, 1m / 3m);
    }

    [Test]
    public void RepeatProjectionIsExactlyDeterministic()
    {
        var profile = new AIAttackModifierProfile(FighterAbilityType.PreserveEnergyOnMiss,
            SpecialType.Calculate, FinisherType.Staggered, specialUse: true, finisherUse: true);
        var cards = new[] { Card(5, cost: 1), Card(4, cost: 1, tier: AttackTier.Tier2) };
        var first = Project(profile, 1, cards);
        var second = Project(profile, 1, cards);
        Assert.That(second.ExpectedDamage, Is.EqualTo(first.ExpectedDamage));
        Assert.That(second.ExpectedEnergySpent, Is.EqualTo(first.ExpectedEnergySpent));
        Assert.That(second.ExpectedAttempts, Is.EqualTo(first.ExpectedAttempts));
        Assert.That(second.CompletionProbability, Is.EqualTo(first.CompletionProbability));
    }

    [Test]
    public void InvalidInputsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => Project(default, 0, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => Project(default, -1, Card()));
        Assert.Throws<ArgumentOutOfRangeException>(() => Project(default, 0));
    }
}
