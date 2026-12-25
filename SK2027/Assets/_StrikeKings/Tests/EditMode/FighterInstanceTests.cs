using System;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class FighterInstanceTests
{
    private FighterData definition;
    private FighterInstance fighter;

    [SetUp]
    public void SetUp()
    {
        definition =
            ScriptableObject.CreateInstance<FighterData>();

        fighter = new FighterInstance(0, definition);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(definition);
    }

    [Test]
    public void Constructor_AssignsExpectedValues()
    {
        Assert.AreEqual(0, fighter.OwnerId);
        Assert.AreSame(definition, fighter.Definition);

        Assert.AreEqual(
            definition.MaxDurability,
            fighter.MaxDurability);
    }

    [Test]
    public void Constructor_RejectsNullDefinition()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new FighterInstance(0, null));
    }

    [Test]
    public void Constructor_RejectsNegativeOwner()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new FighterInstance(-1, definition));
    }

    [Test]
    public void RecordAbilityUse_IncrementsAllScopes()
    {
        fighter.RecordAbilityUse();

        Assert.AreEqual(1, fighter.AttackAbilityUses);
        Assert.AreEqual(1, fighter.TurnAbilityUses);
        Assert.AreEqual(1, fighter.RoundAbilityUses);
        Assert.AreEqual(1, fighter.MatchAbilityUses);
    }

    [Test]
    public void ResetAttackUsage_PreservesOtherScopes()
    {
        fighter.RecordAbilityUse();
        fighter.ResetAttackUsage();

        Assert.AreEqual(0, fighter.AttackAbilityUses);
        Assert.AreEqual(1, fighter.TurnAbilityUses);
        Assert.AreEqual(1, fighter.RoundAbilityUses);
        Assert.AreEqual(1, fighter.MatchAbilityUses);
    }

    [Test]
    public void ResetTurnUsage_PreservesOtherScopes()
    {
        fighter.RecordAbilityUse();
        fighter.ResetTurnUsage();

        Assert.AreEqual(1, fighter.AttackAbilityUses);
        Assert.AreEqual(0, fighter.TurnAbilityUses);
        Assert.AreEqual(1, fighter.RoundAbilityUses);
        Assert.AreEqual(1, fighter.MatchAbilityUses);
    }

    [Test]
    public void ResetRoundUsage_PreservesOtherScopes()
    {
        fighter.RecordAbilityUse();
        fighter.ResetRoundUsage();

        Assert.AreEqual(1, fighter.AttackAbilityUses);
        Assert.AreEqual(1, fighter.TurnAbilityUses);
        Assert.AreEqual(0, fighter.RoundAbilityUses);
        Assert.AreEqual(1, fighter.MatchAbilityUses);
    }

    [Test]
    public void ResetMatchUsage_ClearsAllScopes()
    {
        fighter.RecordAbilityUse();
        fighter.ResetMatchUsage();

        Assert.AreEqual(0, fighter.AttackAbilityUses);
        Assert.AreEqual(0, fighter.TurnAbilityUses);
        Assert.AreEqual(0, fighter.RoundAbilityUses);
        Assert.AreEqual(0, fighter.MatchAbilityUses);
    }

    [TestCase(AbilityUsageScope.PerAttack)]
    [TestCase(AbilityUsageScope.PerTurn)]
    [TestCase(AbilityUsageScope.PerRound)]
    [TestCase(AbilityUsageScope.PerMatch)]
    public void HasRemainingUses_RespectsLimit(
        AbilityUsageScope scope)
    {
        Assert.IsTrue(
            fighter.HasRemainingUses(scope, 1));

        fighter.RecordAbilityUse();

        Assert.IsFalse(
            fighter.HasRemainingUses(scope, 1));
    }

    [Test]
    public void HasRemainingUses_NoneIsUnlimited()
    {
        fighter.RecordAbilityUse();
        fighter.RecordAbilityUse();

        Assert.IsTrue(fighter.HasRemainingUses(
            AbilityUsageScope.None, 0));
    }

    [Test]
    public void Instances_MaintainIndependentUsage()
    {
        var opponent =
            new FighterInstance(1, definition);

        fighter.RecordAbilityUse();

        Assert.AreEqual(1, fighter.MatchAbilityUses);
        Assert.AreEqual(0, opponent.MatchAbilityUses);

        Assert.AreSame(
            fighter.Definition,
            opponent.Definition);
    }

    [Test]
    public void RoundAllowance_SupportsTwoUses()
    {
        fighter.RecordAbilityUse();

        Assert.IsTrue(fighter.HasRemainingUses(
            AbilityUsageScope.PerRound, 2));

        fighter.RecordAbilityUse();

        Assert.IsFalse(fighter.HasRemainingUses(
            AbilityUsageScope.PerRound, 2));

        fighter.ResetRoundUsage();

        Assert.IsTrue(fighter.HasRemainingUses(
            AbilityUsageScope.PerRound, 2));
    }

    [Test]
    public void GetAbilityUsage_RejectsInvalidScope()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            fighter.GetAbilityUsage(
                (AbilityUsageScope)999));
    }

    [Test]
    public void HasRemainingUses_RejectsNegativeLimit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            fighter.HasRemainingUses(
                AbilityUsageScope.PerTurn, -1));
    }
}