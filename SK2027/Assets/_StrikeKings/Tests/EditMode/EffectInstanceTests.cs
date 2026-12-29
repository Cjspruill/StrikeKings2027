using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectInstanceTests
{
    private EffectData definition;

    [SetUp]
    public void SetUp()
    {
        definition =
            ScriptableObject.CreateInstance<EffectData>();

        Configure(SpecialType.Flow);
    }

    [TearDown]
    public void TearDown()
    {
        if (definition != null)
            UnityEngine.Object.DestroyImmediate(definition);
    }

    private void Configure(
        SpecialType special = SpecialType.None,
        FinisherType finisher = FinisherType.None,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        SetField("specialType", special);
        SetField("finisherType", finisher);
        SetField("fightOrFlightChoice", choice);
    }

    private void SetField(string fieldName, object value)
    {
        FieldInfo field = typeof(EffectData).GetField(
            fieldName,
            BindingFlags.Instance |
            BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(definition, value);
    }

    private EffectInstance CreateInstance(
        int instanceId = 1,
        int sourcePlayerId = 0,
        int ownerId = 0,
        int turnNumber = 1,
        int roundNumber = 1)
    {
        return new EffectInstance(
            instanceId,
            sourcePlayerId,
            ownerId,
            definition,
            turnNumber,
            roundNumber);
    }

    [Test]
    public void SpecialInstance_PreservesDefinition()
    {
        EffectInstance instance = CreateInstance(
            instanceId: 10,
            sourcePlayerId: 0,
            ownerId: 0,
            turnNumber: 3,
            roundNumber: 2);

        Assert.AreEqual(10, instance.InstanceId);
        Assert.AreEqual(0, instance.SourcePlayerId);
        Assert.AreEqual(0, instance.OwnerId);

        Assert.AreSame(
            definition, instance.Definition);

        Assert.AreEqual(
            EffectGroup.Special, instance.Group);

        Assert.AreEqual(
            SpecialType.Flow, instance.Special);

        Assert.AreEqual(
            FinisherType.None, instance.Finisher);

        Assert.AreEqual(
            EffectLifetime.CurrentAttackPhaseEnd,
            instance.Lifetime);

        Assert.AreEqual(
            3, instance.ActivationTurnNumber);

        Assert.AreEqual(
            2, instance.ActivationRoundNumber);

        Assert.IsTrue(instance.IsSpecial);
        Assert.IsFalse(instance.IsFinisher);
    }

    [Test]
    public void FinisherInstance_PreservesSourceAndOwner()
    {
        Configure(finisher: FinisherType.Rocked);

        EffectInstance instance = CreateInstance(
            sourcePlayerId: 0,
            ownerId: 1);

        Assert.AreEqual(0, instance.SourcePlayerId);
        Assert.AreEqual(1, instance.OwnerId);

        Assert.AreEqual(
            EffectGroup.Finisher, instance.Group);

        Assert.AreEqual(
            FinisherType.Rocked, instance.Finisher);

        Assert.AreEqual(
            EffectLifetime.NextAffectedAttackPhaseEnd,
            instance.Lifetime);

        Assert.IsFalse(instance.IsSpecial);
        Assert.IsTrue(instance.IsFinisher);
    }

    [Test]
    public void FightOrFlight_PreservesSelectedOutcome()
    {
        Configure(
            special: SpecialType.FightOrFlight,
            choice: FightOrFlightChoice.Fight);

        EffectInstance instance = CreateInstance();

        Assert.AreEqual(
            FightOrFlightChoice.Fight,
            instance.Choice);

        Assert.AreEqual(
            EffectLifetime.NextEligibleOwnerAttackPhaseEnd,
            instance.Lifetime);
    }

    [Test]
    public void SharedDefinition_CreatesIndependentInstances()
    {
        EffectInstance first =
            CreateInstance(instanceId: 1);

        EffectInstance second =
            CreateInstance(
                instanceId: 2,
                sourcePlayerId: 1,
                ownerId: 1);

        Assert.AreNotSame(first, second);

        Assert.AreSame(
            first.Definition, second.Definition);

        Assert.AreNotEqual(
            first.InstanceId, second.InstanceId);

        Assert.AreNotEqual(
            first.OwnerId, second.OwnerId);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void InvalidInstanceId_IsRejected(int id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateInstance(instanceId: id));
    }

    [Test]
    public void InvalidSourcePlayer_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateInstance(sourcePlayerId: -1));
    }

    [Test]
    public void InvalidOwner_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateInstance(ownerId: -1));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void InvalidActivationTurn_IsRejected(int turn)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateInstance(turnNumber: turn));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void InvalidActivationRound_IsRejected(int round)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateInstance(roundNumber: round));
    }

    [Test]
    public void NullDefinition_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(
            () => new EffectInstance(
                1, 0, 0, null, 1, 1));
    }

    [Test]
    public void InvalidDefinition_IsRejected()
    {
        Configure(SpecialType.Taunt);

        Assert.Throws<ArgumentException>(
            () => CreateInstance());
    }

    [Test]
    public void ImmediateSpecial_IsRejected()
    {
        Configure(SpecialType.DigDeep);

        Assert.Throws<ArgumentException>(
            () => CreateInstance());
    }

    [Test]
    public void ImmediateFinisher_IsRejected()
    {
        Configure(finisher: FinisherType.Dazed);

        Assert.Throws<ArgumentException>(
            () => CreateInstance(ownerId: 1));
    }

    [Test]
    public void SpecialWithIncorrectOwner_IsRejected()
    {
        Assert.Throws<ArgumentException>(
            () => CreateInstance(
                sourcePlayerId: 0,
                ownerId: 1));
    }

    [Test]
    public void FinisherWithSameSourceAndOwner_IsRejected()
    {
        Configure(finisher: FinisherType.Staggered);

        Assert.Throws<ArgumentException>(
            () => CreateInstance(
                sourcePlayerId: 0,
                ownerId: 0));
    }
}