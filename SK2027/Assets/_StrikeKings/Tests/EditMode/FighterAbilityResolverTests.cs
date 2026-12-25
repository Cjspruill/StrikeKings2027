using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class FighterAbilityResolverTests
{
    private FighterData definition;
    private FighterInstance fighter;
    private FighterAbilityController controller;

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

    private FighterAbilityResolver CreateResolver(
        FighterAbilityType ability)
    {
        var serialized = new SerializedObject(definition);

        serialized.FindProperty("abilityType").intValue =
            (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        controller = new FighterAbilityController(fighter);

        return new FighterAbilityResolver(controller);
    }

    [Test]
    public void Constructor_RejectsNullController()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new FighterAbilityResolver(null));
    }

    [Test]
    public void SuccessfulExecution_RecordsUsage()
    {
        var ability =
            FighterAbilityType.RetrieveDiscardedEnergy;

        var resolver = CreateResolver(ability);

        Assert.IsTrue(
            ResolveDedicatedAbility(resolver, ability, () => true));

        Assert.AreEqual(1, fighter.TurnAbilityUses);
        Assert.AreEqual(1, fighter.MatchAbilityUses);
        Assert.IsFalse(resolver.IsResolving);
    }

    [Test]
    public void FailedExecution_PreservesUsage()
    {
        var ability =
            FighterAbilityType.RetrieveDiscardedEnergy;

        var resolver = CreateResolver(ability);

        Assert.IsFalse(
            ResolveDedicatedAbility(resolver, ability, () => false));

        Assert.AreEqual(0, fighter.TurnAbilityUses);
        Assert.AreEqual(0, fighter.MatchAbilityUses);
        Assert.IsFalse(resolver.IsResolving);
        Assert.IsTrue(controller.HasRemainingUses());
    }

    [Test]
    public void ExhaustedAbility_RejectsExecution()
    {
        var ability =
            FighterAbilityType.AttackTierSubstitution;

        var resolver = CreateResolver(ability);

        ResolveDedicatedAbility(resolver, ability, () => true);

        bool actionExecuted = false;

        bool result = ResolveDedicatedAbility(resolver, ability, () =>
        {
            actionExecuted = true;
            return true;
        });

        Assert.IsFalse(result);
        Assert.IsFalse(actionExecuted);
        Assert.AreEqual(1, fighter.TurnAbilityUses);
    }

    [Test]
    public void IncorrectAbility_RejectsExecution()
    {
        var resolver = CreateResolver(
            FighterAbilityType.RetrieveDiscardedEnergy);

        bool actionExecuted = false;

        bool result = resolver.TryResolveAttackTierSubstitution(
            () =>
            {
                actionExecuted = true;
                return true;
            });

        Assert.IsFalse(result);
        Assert.IsFalse(actionExecuted);
        Assert.AreEqual(0, fighter.MatchAbilityUses);
    }

    [Test]
    public void RecursiveExecution_IsRejected()
    {
        var ability =
            FighterAbilityType.RetrieveDiscardedEnergy;

        var resolver = CreateResolver(ability);

        bool nestedResult = true;
        bool nestedActionExecuted = false;

        bool outerResult = ResolveDedicatedAbility(resolver, ability,
            () =>
            {
                Assert.IsTrue(resolver.IsResolving);

                nestedResult = ResolveDedicatedAbility(resolver, ability,
                    () =>
                    {
                        nestedActionExecuted = true;
                        return true;
                    });

                return true;
            });

        Assert.IsTrue(outerResult);
        Assert.IsFalse(nestedResult);
        Assert.IsFalse(nestedActionExecuted);
        Assert.AreEqual(1, fighter.MatchAbilityUses);
        Assert.IsFalse(resolver.IsResolving);
    }

    [Test]
    public void Exception_ReleasesResolutionGuard()
    {
        var ability =
            FighterAbilityType.RetrieveDiscardedEnergy;

        var resolver = CreateResolver(ability);

        Assert.Throws<InvalidOperationException>(() =>
            ResolveDedicatedAbility(resolver, ability, () =>
            {
                throw new InvalidOperationException();
            }));

        Assert.IsFalse(resolver.IsResolving);
        Assert.AreEqual(0, fighter.MatchAbilityUses);

        Assert.IsTrue(
            ResolveDedicatedAbility(resolver, ability, () => true));
    }

    [Test]
    public void PassiveAbility_RejectsExecution()
    {
        var resolver = CreateResolver(
            FighterAbilityType.IncreasedHandLimit);

        bool actionExecuted = false;

        bool result = resolver.TryResolveAdditionalTurnDraw(
            () =>
            {
                actionExecuted = true;
                return true;
            });

        Assert.IsFalse(result);
        Assert.IsFalse(actionExecuted);
        Assert.AreEqual(0, fighter.MatchAbilityUses);
    }

    [Test]
    public void AutomaticAbility_RecordsUsage()
    {
        var ability =
            FighterAbilityType.AdditionalTurnDraw;

        var resolver = CreateResolver(ability);

        Assert.IsTrue(
            ResolveDedicatedAbility(resolver, ability, () => true));

        Assert.AreEqual(1, fighter.TurnAbilityUses);
    }

    [Test]
    public void OwnerTurnStart_RestoresExecution()
    {
        var ability =
            FighterAbilityType.RetrieveDiscardedEnergy;

        var resolver = CreateResolver(ability);

        Assert.IsTrue(
            ResolveDedicatedAbility(resolver, ability, () => true));

        controller.OnOwnerTurnStarted();

        Assert.IsTrue(
            ResolveDedicatedAbility(resolver, ability, () => true));

        Assert.AreEqual(1, fighter.TurnAbilityUses);
        Assert.AreEqual(2, fighter.MatchAbilityUses);
    }

    [Test]
    public void NullAction_IsRejected()
    {
        var ability =
            FighterAbilityType.RetrieveDiscardedEnergy;

        var resolver = CreateResolver(ability);

        Assert.Throws<ArgumentNullException>(() =>
            ResolveDedicatedAbility(resolver, ability, null));

        Assert.IsFalse(resolver.IsResolving);
        Assert.AreEqual(0, fighter.MatchAbilityUses);
    }

    [Test]
    public void NoneAbility_RejectsExecution()
    {
        var resolver = CreateResolver(
            FighterAbilityType.None);

        Assert.IsFalse(
            resolver.TryResolveAdditionalTurnDraw(
                () => true));

        Assert.IsFalse(
            resolver.TryResolveDiscardedEnergyRetrieval(
                () => true));

        Assert.IsFalse(
            resolver.TryResolveAttackTierSubstitution(
                () => true));

        Assert.AreEqual(0, fighter.MatchAbilityUses);
    }

    #region Passive Ability Tests

    [TestCase(FighterAbilityType.IncreasedHandLimit, 7)]
    [TestCase(FighterAbilityType.None, 5)]
    [TestCase(FighterAbilityType.IncreasedDamageAndCost, 5)]
    public void HandLimit_ReturnsExpectedValue(
        FighterAbilityType ability,
        int expected)
    {
        var resolver = CreateResolver(ability);

        Assert.AreEqual(
            expected,
            resolver.GetBaseHandLimit());
    }

    [TestCase(FighterAbilityType.IncreasedDamageAndCost, 5)]
    [TestCase(FighterAbilityType.None, 0)]
    [TestCase(FighterAbilityType.IncreasedKickAccuracy, 0)]
    public void DamageModifier_ReturnsExpectedValue(
        FighterAbilityType ability,
        int expected)
    {
        var resolver = CreateResolver(ability);

        Assert.AreEqual(
            expected,
            resolver.GetOrdinaryAttackDamageModifier());
    }

    [TestCase(FighterAbilityType.IncreasedDamageAndCost, 1)]
    [TestCase(FighterAbilityType.None, 0)]
    [TestCase(FighterAbilityType.PreserveEnergyOnMiss, 0)]
    public void EnergyCostModifier_ReturnsExpectedValue(
        FighterAbilityType ability,
        int expected)
    {
        var resolver = CreateResolver(ability);

        Assert.AreEqual(
            expected,
            resolver.GetOrdinaryAttackEnergyCostModifier());
    }

    [TestCase(FighterAbilityType.AdditionalSpecialAllowance, 2)]
    [TestCase(FighterAbilityType.None, 1)]
    [TestCase(FighterAbilityType.IncreasedHandLimit, 1)]
    public void SpecialAllowance_ReturnsExpectedValue(
        FighterAbilityType ability,
        int expected)
    {
        var resolver = CreateResolver(ability);

        Assert.AreEqual(
            expected,
            resolver.GetRegularSpecialAllowance());
    }

    [TestCase(FighterAbilityType.IncreasedKickAccuracy, true, 1)]
    [TestCase(FighterAbilityType.IncreasedKickAccuracy, false, 0)]
    [TestCase(FighterAbilityType.None, true, 0)]
    [TestCase(FighterAbilityType.None, false, 0)]
    [TestCase(FighterAbilityType.IncreasedDamageAndCost, true, 0)]
    public void AccuracyModifier_ReturnsExpectedValue(
        FighterAbilityType ability,
        bool isKick,
        int expected)
    {
        var resolver = CreateResolver(ability);

        Assert.AreEqual(
            expected,
            resolver.GetOrdinaryAttackAccuracyModifier(isKick));
    }

    [TestCase(FighterAbilityType.PreserveEnergyOnMiss, true)]
    [TestCase(FighterAbilityType.None, false)]
    [TestCase(FighterAbilityType.IncreasedDamageAndCost, false)]
    public void EnergyPreservation_ReturnsExpectedValue(
        FighterAbilityType ability,
        bool expected)
    {
        var resolver = CreateResolver(ability);

        Assert.AreEqual(
            expected,
            resolver.PreservesEnergyOnOrdinaryAttackMiss());
    }

    [TestCase(FighterAbilityType.IncreasedHandLimit)]
    [TestCase(FighterAbilityType.IncreasedDamageAndCost)]
    [TestCase(FighterAbilityType.AdditionalSpecialAllowance)]
    [TestCase(FighterAbilityType.IncreasedKickAccuracy)]
    [TestCase(FighterAbilityType.PreserveEnergyOnMiss)]
    public void PassiveQueries_DoNotConsumeUsage(
        FighterAbilityType ability)
    {
        var resolver = CreateResolver(ability);

        for (int i = 0; i < 10; i++)
        {
            resolver.GetBaseHandLimit();
            resolver.GetOrdinaryAttackDamageModifier();
            resolver.GetOrdinaryAttackEnergyCostModifier();
            resolver.GetRegularSpecialAllowance();
            resolver.GetOrdinaryAttackAccuracyModifier(true);
            resolver.PreservesEnergyOnOrdinaryAttackMiss();
        }

        Assert.AreEqual(0, fighter.AttackAbilityUses);
        Assert.AreEqual(0, fighter.TurnAbilityUses);
        Assert.AreEqual(0, fighter.RoundAbilityUses);
        Assert.AreEqual(0, fighter.MatchAbilityUses);

        Assert.IsFalse(resolver.IsResolving);
        Assert.IsTrue(controller.HasRemainingUses());
    }

    #endregion

    #region Automatic and Optional Ability Tests

    private bool CanResolveDedicatedAbility(
        FighterAbilityResolver resolver,
        FighterAbilityType ability)
    {
        switch (ability)
        {
            case FighterAbilityType.AdditionalTurnDraw:
                return resolver.CanResolveAdditionalTurnDraw();

            case FighterAbilityType.RetrieveDiscardedEnergy:
                return resolver.CanResolveDiscardedEnergyRetrieval();

            case FighterAbilityType.AttackTierSubstitution:
                return resolver.CanResolveAttackTierSubstitution();

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(ability));
        }
    }

    private bool ResolveDedicatedAbility(
        FighterAbilityResolver resolver,
        FighterAbilityType ability,
        Func<bool> action)
    {
        switch (ability)
        {
            case FighterAbilityType.AdditionalTurnDraw:
                return resolver.TryResolveAdditionalTurnDraw(action);

            case FighterAbilityType.RetrieveDiscardedEnergy:
                return resolver.TryResolveDiscardedEnergyRetrieval(action);

            case FighterAbilityType.AttackTierSubstitution:
                return resolver.TryResolveAttackTierSubstitution(action);

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(ability));
        }
    }

    [TestCase(FighterAbilityType.AdditionalTurnDraw)]
    [TestCase(FighterAbilityType.RetrieveDiscardedEnergy)]
    [TestCase(FighterAbilityType.AttackTierSubstitution)]
    public void DedicatedAbility_IsInitiallyAvailable(
        FighterAbilityType ability)
    {
        var resolver = CreateResolver(ability);

        Assert.IsTrue(
            CanResolveDedicatedAbility(resolver, ability));

        Assert.AreEqual(0, fighter.MatchAbilityUses);
    }

    [TestCase(FighterAbilityType.AdditionalTurnDraw)]
    [TestCase(FighterAbilityType.RetrieveDiscardedEnergy)]
    [TestCase(FighterAbilityType.AttackTierSubstitution)]
    public void DedicatedAbility_SuccessConsumesAllowance(
        FighterAbilityType ability)
    {
        var resolver = CreateResolver(ability);

        int executionCount = 0;

        bool result = ResolveDedicatedAbility(
            resolver,
            ability,
            () =>
            {
                executionCount++;
                return true;
            });

        Assert.IsTrue(result);
        Assert.AreEqual(1, executionCount);
        Assert.AreEqual(1, fighter.TurnAbilityUses);
        Assert.AreEqual(1, fighter.MatchAbilityUses);

        Assert.IsFalse(
            CanResolveDedicatedAbility(resolver, ability));
    }

    [TestCase(FighterAbilityType.AdditionalTurnDraw)]
    [TestCase(FighterAbilityType.RetrieveDiscardedEnergy)]
    [TestCase(FighterAbilityType.AttackTierSubstitution)]
    public void DedicatedAbility_FailurePreservesAllowance(
        FighterAbilityType ability)
    {
        var resolver = CreateResolver(ability);

        Assert.IsFalse(
            ResolveDedicatedAbility(
                resolver,
                ability,
                () => false));

        Assert.IsTrue(
            CanResolveDedicatedAbility(resolver, ability));

        Assert.AreEqual(0, fighter.TurnAbilityUses);
        Assert.AreEqual(0, fighter.MatchAbilityUses);
    }

    [TestCase(FighterAbilityType.AdditionalTurnDraw)]
    [TestCase(FighterAbilityType.RetrieveDiscardedEnergy)]
    [TestCase(FighterAbilityType.AttackTierSubstitution)]
    public void DedicatedAbility_RejectsIncorrectFighter(
        FighterAbilityType ability)
    {
        var resolver = CreateResolver(
            FighterAbilityType.IncreasedHandLimit);

        bool executed = false;

        Assert.IsFalse(
            CanResolveDedicatedAbility(resolver, ability));

        Assert.IsFalse(
            ResolveDedicatedAbility(
                resolver,
                ability,
                () =>
                {
                    executed = true;
                    return true;
                }));

        Assert.IsFalse(executed);
        Assert.AreEqual(0, fighter.MatchAbilityUses);
    }

    [TestCase(FighterAbilityType.AdditionalTurnDraw)]
    [TestCase(FighterAbilityType.RetrieveDiscardedEnergy)]
    [TestCase(FighterAbilityType.AttackTierSubstitution)]
    public void DedicatedAbility_RejectsRepeatedExecution(
        FighterAbilityType ability)
    {
        var resolver = CreateResolver(ability);

        Assert.IsTrue(
            ResolveDedicatedAbility(
                resolver,
                ability,
                () => true));

        bool executed = false;

        Assert.IsFalse(
            ResolveDedicatedAbility(
                resolver,
                ability,
                () =>
                {
                    executed = true;
                    return true;
                }));

        Assert.IsFalse(executed);
        Assert.AreEqual(1, fighter.MatchAbilityUses);
    }

    [TestCase(FighterAbilityType.AdditionalTurnDraw)]
    [TestCase(FighterAbilityType.RetrieveDiscardedEnergy)]
    [TestCase(FighterAbilityType.AttackTierSubstitution)]
    public void DedicatedAbility_ResetsOnOwnerTurnStart(
        FighterAbilityType ability)
    {
        var resolver = CreateResolver(ability);

        Assert.IsTrue(
            ResolveDedicatedAbility(
                resolver,
                ability,
                () => true));

        controller.OnOwnerTurnStarted();

        Assert.IsTrue(
            CanResolveDedicatedAbility(resolver, ability));

        Assert.IsTrue(
            ResolveDedicatedAbility(
                resolver,
                ability,
                () => true));

        Assert.AreEqual(1, fighter.TurnAbilityUses);
        Assert.AreEqual(2, fighter.MatchAbilityUses);
    }

    #endregion
}