using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class ModifierResolverTests
{
    private EffectController effects;

    private readonly List<EffectData> definitions =
        new List<EffectData>();

    [SetUp]
    public void SetUp()
    {
        effects = new EffectController(0);
    }

    [TearDown]
    public void TearDown()
    {
        effects.Dispose();

        foreach (EffectData definition in definitions)
        {
            if (definition != null)
                UnityEngine.Object.DestroyImmediate(
                    definition);
        }

        definitions.Clear();
    }

    private EffectData CreateDefinition(
        SpecialType special = SpecialType.None,
        FinisherType finisher = FinisherType.None,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        EffectData definition =
            ScriptableObject.CreateInstance<EffectData>();

        definitions.Add(definition);

        SetField(definition, "specialType", special);
        SetField(definition, "finisherType", finisher);
        SetField(definition, "fightOrFlightChoice", choice);

        return definition;
    }

    private static void SetField(
        EffectData definition,
        string name,
        object value)
    {
        FieldInfo field = typeof(EffectData).GetField(
            name,
            BindingFlags.Instance |
            BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(definition, value);
    }

    private EffectInstance ApplySpecial(
        SpecialType special,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None,
        bool bind = true)
    {
        var instance = new EffectInstance(
            1, 0, 0,
            CreateDefinition(
                special: special,
                choice: choice),
            3, 2);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            effects.TryApplyEffect(instance));

        if (bind &&
            instance.Lifetime ==
                EffectLifetime.NextEligibleOwnerAttackPhaseEnd)
        {
            Assert.IsTrue(
                effects.TryBindLifetimeTurn(
                    instance, 0, 3));
        }

        return instance;
    }

    private EffectInstance ApplyFinisher(
        FinisherType finisher)
    {
        var instance = new EffectInstance(
            2, 1, 0,
            CreateDefinition(finisher: finisher),
            2, 1);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            effects.TryApplyEffect(instance));

        Assert.IsTrue(
            effects.TryBindLifetimeTurn(
                instance, 0, 3));

        return instance;
    }

    private AttackEffectModifiers Evaluate(
        int turn = 3,
        int round = 2)
    {
        return ModifierResolver.EvaluateAttackModifiers(
            effects, turn, round);
    }

    private static void AssertNeutral(
        AttackEffectModifiers result)
    {
        Assert.AreEqual(0, result.EnergyCostModifier);
        Assert.AreEqual(0, result.AccuracyThresholdModifier);
        Assert.AreEqual(0, result.AccuracyRollModifier);
        Assert.AreEqual(0, result.FlatDamageModifier);

        Assert.IsFalse(result.HalveDamage);
        Assert.IsFalse(result.BurnOutActive);
        Assert.IsFalse(result.StunnedActive);

        Assert.IsNull(result.AccuracyRollBonusEffect);
        Assert.IsNull(result.DamageBonusEffect);
        Assert.IsNull(result.StaggerEffect);
    }

    [Test]
    public void NoEffects_ReturnsNeutralModifiers()
    {
        AssertNeutral(Evaluate());
    }

    [Test]
    public void Flow_ReducesEnergyCost()
    {
        ApplySpecial(SpecialType.Flow);

        Assert.AreEqual(
            -1, Evaluate().EnergyCostModifier);
    }

    [Test]
    public void BurnOut_EnablesExpandedLinking()
    {
        ApplySpecial(SpecialType.BurnOut);

        Assert.IsTrue(Evaluate().BurnOutActive);
        Assert.IsFalse(Evaluate().StunnedActive);
    }

    [Test]
    public void Rocked_IncreasesAccuracyThreshold()
    {
        ApplyFinisher(FinisherType.Rocked);

        AttackEffectModifiers result = Evaluate();

        Assert.AreEqual(
            1, result.AccuracyThresholdModifier);

        Assert.AreEqual(
            0, result.AccuracyRollModifier);
    }

    [Test]
    public void Stunned_DisablesLinkBenefits()
    {
        ApplyFinisher(FinisherType.Stunned);

        Assert.IsTrue(Evaluate().StunnedActive);
    }

    [TestCase(SpecialType.Calculate)]
    [TestCase(SpecialType.SideStep)]
    public void AccuracyBonus_ReturnsRollModifier(
        SpecialType special)
    {
        EffectInstance instance = ApplySpecial(special);

        AttackEffectModifiers result = Evaluate();

        Assert.AreEqual(
            1, result.AccuracyRollModifier);

        Assert.AreSame(
            instance, result.AccuracyRollBonusEffect);

        Assert.IsFalse(instance.HasConsumedSingleUse);
    }

    [TestCase(SpecialType.AdrenalineRush,
        FightOrFlightChoice.None)]
    [TestCase(SpecialType.FightOrFlight,
        FightOrFlightChoice.Fight)]
    public void DamageBonus_ReturnsFlatModifier(
        SpecialType special,
        FightOrFlightChoice choice)
    {
        EffectInstance instance =
            ApplySpecial(special, choice);

        AttackEffectModifiers result = Evaluate();

        Assert.AreEqual(5, result.FlatDamageModifier);

        Assert.AreSame(
            instance, result.DamageBonusEffect);

        Assert.IsFalse(instance.HasConsumedSingleUse);
    }

    [Test]
    public void Staggered_ReturnsDamageHalving()
    {
        EffectInstance instance =
            ApplyFinisher(FinisherType.Staggered);

        AttackEffectModifiers result = Evaluate();

        Assert.IsTrue(result.HalveDamage);

        Assert.AreSame(
            instance, result.StaggerEffect);

        Assert.IsFalse(instance.HasConsumedSingleUse);
    }

    [TestCase(SpecialType.Calculate)]
    [TestCase(SpecialType.SideStep)]
    [TestCase(SpecialType.AdrenalineRush)]
    public void UnboundSpecial_ProvidesNoModifier(
        SpecialType special)
    {
        ApplySpecial(special, bind: false);

        AssertNeutral(Evaluate());
    }

    [TestCase(SpecialType.Calculate)]
    [TestCase(SpecialType.SideStep)]
    public void ConsumedAccuracyBonus_IsIgnored(
        SpecialType special)
    {
        EffectInstance instance = ApplySpecial(special);

        Assert.IsTrue(
            effects.TryConsumeSingleUse(instance));

        AssertNeutral(Evaluate());
    }

    [TestCase(SpecialType.AdrenalineRush,
        FightOrFlightChoice.None)]
    [TestCase(SpecialType.FightOrFlight,
        FightOrFlightChoice.Fight)]
    public void ConsumedDamageBonus_IsIgnored(
        SpecialType special,
        FightOrFlightChoice choice)
    {
        EffectInstance instance =
            ApplySpecial(special, choice);

        Assert.IsTrue(
            effects.TryConsumeSingleUse(instance));

        AssertNeutral(Evaluate());
    }

    [Test]
    public void ConsumedStaggered_IsIgnored()
    {
        EffectInstance instance =
            ApplyFinisher(FinisherType.Staggered);

        Assert.IsTrue(
            effects.TryConsumeSingleUse(instance));

        AssertNeutral(Evaluate());
    }

    [Test]
    public void FlowAndRocked_Coexist()
    {
        ApplySpecial(SpecialType.Flow);
        ApplyFinisher(FinisherType.Rocked);

        AttackEffectModifiers result = Evaluate();

        Assert.AreEqual(-1, result.EnergyCostModifier);

        Assert.AreEqual(
            1, result.AccuracyThresholdModifier);
    }

    [Test]
    public void BurnOutAndStunned_ReturnIndependentFlags()
    {
        ApplySpecial(SpecialType.BurnOut);
        ApplyFinisher(FinisherType.Stunned);

        AttackEffectModifiers result = Evaluate();

        Assert.IsTrue(result.BurnOutActive);
        Assert.IsTrue(result.StunnedActive);
    }

    [Test]
    public void DamageBonusAndStaggered_Coexist()
    {
        ApplySpecial(SpecialType.AdrenalineRush);
        ApplyFinisher(FinisherType.Staggered);

        AttackEffectModifiers result = Evaluate();

        Assert.AreEqual(5, result.FlatDamageModifier);
        Assert.IsTrue(result.HalveDamage);
    }

    [TestCase(0, 2)]
    [TestCase(-1, 2)]
    [TestCase(3, 0)]
    [TestCase(3, -1)]
    public void InvalidContext_IsRejected(
        int turn,
        int round)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Evaluate(turn, round));
    }

    [Test]
    public void NullController_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(
            () => ModifierResolver.EvaluateAttackModifiers(
                null, 3, 2));
    }

    [Test]
    public void DisposedController_IsRejected()
    {
        effects.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => Evaluate());
    }

    [TestCase(2, 2)]
    [TestCase(4, 2)]
    [TestCase(3, 3)]
    public void NonMatchingTurnOrRound_ProvidesNoModifier(
        int turn,
        int round)
    {
        ApplySpecial(SpecialType.Flow);

        AssertNeutral(Evaluate(turn, round));
    }

    [Test]
    public void ExpiredEffect_ProvidesNoModifier()
    {
        EffectInstance instance =
            ApplySpecial(SpecialType.Flow);

        effects.TryRemoveEffect(instance);

        AssertNeutral(Evaluate());
    }
}