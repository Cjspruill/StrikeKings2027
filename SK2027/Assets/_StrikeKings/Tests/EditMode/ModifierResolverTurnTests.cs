using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class ModifierResolverTurnTests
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
        FinisherType finisher = FinisherType.None)
    {
        EffectData definition =
            ScriptableObject.CreateInstance<EffectData>();

        definitions.Add(definition);

        SetField(definition, "specialType", special);
        SetField(definition, "finisherType", finisher);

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
        SpecialType special)
    {
        var instance = new EffectInstance(
            1,
            0,
            0,
            CreateDefinition(special: special),
            3,
            2);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            effects.TryApplyEffect(instance));

        return instance;
    }

    private EffectInstance ApplyFinisher(
        FinisherType finisher,
        bool bind = true)
    {
        var instance = new EffectInstance(
            2,
            1,
            0,
            CreateDefinition(finisher: finisher),
            2,
            1);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            effects.TryApplyEffect(instance));

        if (bind)
        {
            Assert.IsTrue(
                effects.TryBindLifetimeTurn(
                    instance, 0, 3));
        }

        return instance;
    }

    private TurnEffectModifiers Evaluate(
        int activePlayer = 0,
        int turn = 3,
        int round = 2)
    {
        return ModifierResolver.EvaluateTurnModifiers(
            effects,
            activePlayer,
            turn,
            round);
    }

    [Test]
    public void NoEffects_ReturnsBaseAllowance()
    {
        TurnEffectModifiers result = Evaluate();

        Assert.IsTrue(result.IsOwnerTurn);

        Assert.AreEqual(
            EnergySystem.BasePlacementAllowance,
            result.BaseEnergyPlacementAllowance);

        Assert.AreEqual(0, result.EnergyPlacementBonus);

        Assert.AreEqual(
            2, result.EffectiveEnergyPlacementAllowance);

        Assert.IsFalse(result.EnergyPlacementPrevented);
        Assert.IsFalse(result.RegularSpecialsPrevented);
    }

    [Test]
    public void DeepBreath_IncreasesPlacementAllowance()
    {
        ApplySpecial(SpecialType.DeepBreath);

        TurnEffectModifiers result = Evaluate();

        Assert.AreEqual(
            2, result.BaseEnergyPlacementAllowance);

        Assert.AreEqual(1, result.EnergyPlacementBonus);

        Assert.AreEqual(
            3, result.EffectiveEnergyPlacementAllowance);
    }

    [Test]
    public void Drained_ReducesBasePlacementAllowance()
    {
        ApplyFinisher(FinisherType.Drained);

        TurnEffectModifiers result = Evaluate();

        Assert.AreEqual(
            1, result.BaseEnergyPlacementAllowance);

        Assert.AreEqual(0, result.EnergyPlacementBonus);

        Assert.AreEqual(
            1, result.EffectiveEnergyPlacementAllowance);

        Assert.IsFalse(result.EnergyPlacementPrevented);
    }

    [Test]
    public void Paralyzed_PreventsEnergyPlacement()
    {
        ApplyFinisher(FinisherType.Paralyzed);

        TurnEffectModifiers result = Evaluate();

        Assert.AreEqual(
            0, result.EffectiveEnergyPlacementAllowance);

        Assert.IsTrue(result.EnergyPlacementPrevented);
    }

    [Test]
    public void DrainedAndDeepBreath_ResultInTwoPlacements()
    {
        ApplySpecial(SpecialType.DeepBreath);
        ApplyFinisher(FinisherType.Drained);

        TurnEffectModifiers result = Evaluate();

        Assert.AreEqual(
            1, result.BaseEnergyPlacementAllowance);

        Assert.AreEqual(1, result.EnergyPlacementBonus);

        Assert.AreEqual(
            2, result.EffectiveEnergyPlacementAllowance);
    }

    [Test]
    public void ParalyzedAndDeepBreath_RemainZero()
    {
        ApplySpecial(SpecialType.DeepBreath);
        ApplyFinisher(FinisherType.Paralyzed);

        TurnEffectModifiers result = Evaluate();

        Assert.AreEqual(
            0, result.BaseEnergyPlacementAllowance);

        Assert.AreEqual(0, result.EnergyPlacementBonus);

        Assert.AreEqual(
            0, result.EffectiveEnergyPlacementAllowance);

        Assert.IsTrue(result.EnergyPlacementPrevented);
    }

    [Test]
    public void Confused_PreventsRegularSpecials()
    {
        ApplyFinisher(FinisherType.Confused);

        TurnEffectModifiers result = Evaluate();

        Assert.IsTrue(result.RegularSpecialsPrevented);

        Assert.AreEqual(
            2, result.EffectiveEnergyPlacementAllowance);
    }

    [Test]
    public void Confused_DoesNotCancelExistingDeepBreath()
    {
        EffectInstance special =
            ApplySpecial(SpecialType.DeepBreath);

        ApplyFinisher(FinisherType.Confused);

        TurnEffectModifiers result = Evaluate();

        Assert.IsTrue(result.RegularSpecialsPrevented);

        Assert.AreEqual(
            3, result.EffectiveEnergyPlacementAllowance);

        Assert.IsTrue(special.IsActive);

        Assert.AreSame(
            special, effects.ActiveSpecial);
    }

    [TestCase(FinisherType.Confused)]
    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    public void UnboundFinisher_DoesNotModifyCurrentTurn(
        FinisherType finisher)
    {
        ApplyFinisher(finisher, bind: false);

        TurnEffectModifiers result = Evaluate();

        Assert.AreEqual(
            2, result.EffectiveEnergyPlacementAllowance);

        Assert.IsFalse(result.RegularSpecialsPrevented);
    }

    [TestCase(FinisherType.Confused)]
    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    public void OpponentTurn_DoesNotApplyOwnerRestrictions(
        FinisherType finisher)
    {
        ApplyFinisher(finisher);

        TurnEffectModifiers result =
            Evaluate(activePlayer: 1);

        Assert.IsFalse(result.IsOwnerTurn);

        Assert.AreEqual(
            2, result.EffectiveEnergyPlacementAllowance);

        Assert.IsFalse(result.RegularSpecialsPrevented);
    }

    [Test]
    public void OpponentTurn_DoesNotApplyDeepBreathBonus()
    {
        ApplySpecial(SpecialType.DeepBreath);

        TurnEffectModifiers result =
            Evaluate(activePlayer: 1);

        Assert.IsFalse(result.IsOwnerTurn);

        Assert.AreEqual(0, result.EnergyPlacementBonus);
    }

    [TestCase(2, 1)]
    [TestCase(4, 2)]
    [TestCase(3, 3)]
    public void DeepBreath_RejectsNonMatchingTurnOrRound(
        int turn,
        int round)
    {
        ApplySpecial(SpecialType.DeepBreath);

        TurnEffectModifiers result =
            Evaluate(turn: turn, round: round);

        Assert.AreEqual(
            2, result.EffectiveEnergyPlacementAllowance);
    }

    [Test]
    public void ExpiredFinisher_ProvidesNoRestriction()
    {
        EffectInstance instance =
            ApplyFinisher(FinisherType.Paralyzed);

        effects.TryRemoveEffect(instance);

        TurnEffectModifiers result = Evaluate();

        Assert.AreEqual(
            2, result.EffectiveEnergyPlacementAllowance);

        Assert.IsFalse(result.EnergyPlacementPrevented);
    }

    [Test]
    public void Flow_DoesNotModifyPlacementAllowance()
    {
        ApplySpecial(SpecialType.Flow);

        TurnEffectModifiers result = Evaluate();

        Assert.AreEqual(
            2, result.EffectiveEnergyPlacementAllowance);
    }

    [Test]
    public void Evaluation_DoesNotConsumeOrExpireEffects()
    {
        EffectInstance special =
            ApplySpecial(SpecialType.DeepBreath);

        EffectInstance finisher =
            ApplyFinisher(FinisherType.Drained);

        Evaluate();
        Evaluate();

        Assert.IsTrue(special.IsActive);
        Assert.IsTrue(finisher.IsActive);

        Assert.AreEqual(2, effects.ActiveEffectCount);
    }

    [Test]
    public void NegativeActivePlayer_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Evaluate(activePlayer: -1));
    }

    [TestCase(0, 2)]
    [TestCase(-1, 2)]
    [TestCase(3, 0)]
    [TestCase(3, -1)]
    public void InvalidTurnOrRound_IsRejected(
        int turn,
        int round)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Evaluate(turn: turn, round: round));
    }

    [Test]
    public void NullController_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(
            () => ModifierResolver.EvaluateTurnModifiers(
                null, 0, 3, 2));
    }

    [Test]
    public void DisposedController_IsRejected()
    {
        effects.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => Evaluate());
    }
}