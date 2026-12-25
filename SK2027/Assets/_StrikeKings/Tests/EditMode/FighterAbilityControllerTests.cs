using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class FighterAbilityControllerTests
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

    private FighterAbilityController CreateController(
        FighterAbilityType ability)
    {
        var serialized = new SerializedObject(definition);

        serialized.FindProperty("abilityType").intValue =
            (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return new FighterAbilityController(fighter);
    }

    [Test]
    public void Constructor_RejectsNullFighter()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new FighterAbilityController(null));
    }

    [TestCase(
        FighterAbilityType.IncreasedHandLimit)]
    [TestCase(
        FighterAbilityType.IncreasedDamageAndCost)]
    [TestCase(
        FighterAbilityType.AdditionalSpecialAllowance)]
    [TestCase(
        FighterAbilityType.IncreasedKickAccuracy)]
    [TestCase(
        FighterAbilityType.PreserveEnergyOnMiss)]
    public void PassiveAbilities_AreUnlimited(
        FighterAbilityType ability)
    {
        var controller = CreateController(ability);

        Assert.IsTrue(controller.IsPassive);

        Assert.AreEqual(
            AbilityUsageScope.None,
            controller.UsageScope);

        Assert.IsTrue(controller.HasRemainingUses());

        Assert.AreEqual(
            int.MaxValue,
            controller.GetRemainingUses());
    }

    [TestCase(
        FighterAbilityType.RetrieveDiscardedEnergy)]
    [TestCase(
        FighterAbilityType.AttackTierSubstitution)]
    public void OptionalAbilities_AreLimitedPerTurn(
        FighterAbilityType ability)
    {
        var controller = CreateController(ability);

        Assert.IsTrue(controller.IsOptional);

        Assert.AreEqual(
            AbilityUsageScope.PerTurn,
            controller.UsageScope);

        Assert.AreEqual(1, controller.MaximumUses);
    }

    [Test]
    public void BonesAbility_IsAutomatic()
    {
        var controller = CreateController(
            FighterAbilityType.AdditionalTurnDraw);

        Assert.IsTrue(controller.IsAutomatic);

        Assert.AreEqual(
            AbilityUsageScope.PerTurn,
            controller.UsageScope);

        Assert.AreEqual(1, controller.MaximumUses);
    }

    [Test]
    public void CommittedUse_ConsumesAllowance()
    {
        var controller = CreateController(
            FighterAbilityType.RetrieveDiscardedEnergy);

        Assert.IsTrue(
            controller.TryRecordCommittedUse());

        Assert.IsFalse(controller.HasRemainingUses());

        Assert.AreEqual(
            0,
            controller.GetRemainingUses());
    }

    [Test]
    public void CommittedUse_RejectsExhaustedAllowance()
    {
        var controller = CreateController(
            FighterAbilityType.AttackTierSubstitution);

        Assert.IsTrue(
            controller.TryRecordCommittedUse());

        Assert.IsFalse(
            controller.TryRecordCommittedUse());

        Assert.AreEqual(1, fighter.TurnAbilityUses);
    }

    [Test]
    public void OwnerTurnStart_RestoresAllowance()
    {
        var controller = CreateController(
            FighterAbilityType.RetrieveDiscardedEnergy);

        controller.TryRecordCommittedUse();

        controller.OnOwnerTurnStarted();

        Assert.IsTrue(controller.HasRemainingUses());

        Assert.AreEqual(
            1,
            controller.GetRemainingUses());

        Assert.AreEqual(1, fighter.MatchAbilityUses);
    }

    [Test]
    public void AttackStart_DoesNotRestoreTurnAllowance()
    {
        var controller = CreateController(
            FighterAbilityType.AttackTierSubstitution);

        controller.TryRecordCommittedUse();

        controller.OnAttackStarted();

        Assert.IsFalse(controller.HasRemainingUses());
    }

    [Test]
    public void RoundStart_DoesNotResetTurnUsage()
    {
        var controller = CreateController(
            FighterAbilityType.RetrieveDiscardedEnergy);

        controller.TryRecordCommittedUse();

        controller.OnRoundStarted();

        Assert.AreEqual(0, fighter.RoundAbilityUses);
        Assert.AreEqual(1, fighter.TurnAbilityUses);
    }

    [Test]
    public void Greg_HasTwoRegularSpecials()
    {
        var controller = CreateController(
            FighterAbilityType.AdditionalSpecialAllowance);

        Assert.AreEqual(
            2,
            controller.GetRegularSpecialAllowance());
    }

    [Test]
    public void OtherFighters_HaveOneRegularSpecial()
    {
        var controller = CreateController(
            FighterAbilityType.IncreasedHandLimit);

        Assert.AreEqual(
            1,
            controller.GetRegularSpecialAllowance());
    }

    [Test]
    public void PassiveAbility_DoesNotConsumeUsage()
    {
        var controller = CreateController(
            FighterAbilityType.IncreasedKickAccuracy);

        Assert.IsFalse(
            controller.TryRecordCommittedUse());

        Assert.AreEqual(0, fighter.MatchAbilityUses);
    }

    [Test]
    public void NoneAbility_IsUnavailable()
    {
        var controller = CreateController(
            FighterAbilityType.None);

        Assert.IsFalse(controller.HasRemainingUses());

        Assert.IsFalse(
            controller.TryRecordCommittedUse());

        Assert.AreEqual(
            0,
            controller.GetRemainingUses());
    }

    [Test]
    public void MatchStart_ResetsAllUsage()
    {
        var controller = CreateController(
            FighterAbilityType.RetrieveDiscardedEnergy);

        controller.TryRecordCommittedUse();

        controller.OnMatchStarted();

        Assert.AreEqual(0, fighter.AttackAbilityUses);
        Assert.AreEqual(0, fighter.TurnAbilityUses);
        Assert.AreEqual(0, fighter.RoundAbilityUses);
        Assert.AreEqual(0, fighter.MatchAbilityUses);
    }
}