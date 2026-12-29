using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectControllerRemovalTests
{
    private EffectController controller;

    private readonly List<EffectData> definitions =
        new List<EffectData>();

    [SetUp]
    public void SetUp()
    {
        controller = new EffectController(0);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (EffectData definition in definitions)
        {
            if (definition != null)
                Object.DestroyImmediate(definition);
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

    private EffectInstance CreateSpecial(
        int id,
        SpecialType special,
        int ownerId = 0)
    {
        return new EffectInstance(
            id,
            ownerId,
            ownerId,
            CreateDefinition(special: special),
            3,
            2);
    }

    private EffectInstance CreateFinisher(
        int id,
        FinisherType finisher)
    {
        return new EffectInstance(
            id,
            1,
            0,
            CreateDefinition(finisher: finisher),
            3,
            2);
    }

    [TestCase(SpecialType.DigDeep)]
    [TestCase(SpecialType.SecondWind)]
    public void ImmediateSpecial_LeavesEmptySlot(
        SpecialType special)
    {
        EffectData definition =
            CreateDefinition(special: special);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            controller.TryCommitImmediateEffect(
                1, 0, definition));

        Assert.IsNull(controller.ActiveSpecial);
        Assert.IsFalse(controller.HasActiveSpecial);
    }

    [TestCase(FinisherType.Dazed)]
    [TestCase(FinisherType.Winded)]
    public void ImmediateFinisher_LeavesEmptySlot(
        FinisherType finisher)
    {
        EffectData definition =
            CreateDefinition(finisher: finisher);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            controller.TryCommitImmediateEffect(
                1, 1, definition));

        Assert.IsNull(controller.ActiveFinisher);
    }

    [Test]
    public void ImmediateSpecial_ReplacesOnlySpecial()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Rocked);

        controller.TryApplyEffect(special);
        controller.TryApplyEffect(finisher);

        EffectData immediate =
            CreateDefinition(
                special: SpecialType.SecondWind);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Replaced,
            controller.TryCommitImmediateEffect(
                3, 0, immediate));

        Assert.IsTrue(special.IsExpired);
        Assert.IsNull(controller.ActiveSpecial);

        Assert.AreSame(
            finisher, controller.ActiveFinisher);

        Assert.IsTrue(finisher.IsActive);
        Assert.AreEqual(1, controller.ActiveEffectCount);
    }

    [Test]
    public void ImmediateFinisher_ReplacesOnlyFinisher()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Rocked);

        controller.TryApplyEffect(special);
        controller.TryApplyEffect(finisher);

        EffectData immediate =
            CreateDefinition(
                finisher: FinisherType.Winded);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Replaced,
            controller.TryCommitImmediateEffect(
                3, 1, immediate));

        Assert.IsTrue(finisher.IsExpired);
        Assert.IsNull(controller.ActiveFinisher);

        Assert.AreSame(
            special, controller.ActiveSpecial);

        Assert.IsTrue(special.IsActive);
    }

    [Test]
    public void Flight_ReplacesExistingSpecial()
    {
        EffectInstance previous =
            CreateSpecial(1, SpecialType.Calculate);

        controller.TryApplyEffect(previous);

        EffectData flight = CreateDefinition(
            special: SpecialType.FightOrFlight,
            choice: FightOrFlightChoice.Flight);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Replaced,
            controller.TryCommitImmediateEffect(
                2, 0, flight));

        Assert.IsTrue(previous.IsExpired);
        Assert.IsNull(controller.ActiveSpecial);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void InvalidActivationId_IsRejected(int id)
    {
        EffectData definition =
            CreateDefinition(
                special: SpecialType.SecondWind);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryCommitImmediateEffect(
                id, 0, definition));
    }

    [Test]
    public void NullDefinition_IsRejected()
    {
        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryCommitImmediateEffect(
                1, 0, null));
    }

    [Test]
    public void InvalidDefinition_IsRejected()
    {
        EffectData definition =
            CreateDefinition(special: SpecialType.Taunt);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryCommitImmediateEffect(
                1, 0, definition));
    }

    [Test]
    public void PersistentDefinition_IsRejected()
    {
        EffectData definition =
            CreateDefinition(special: SpecialType.Flow);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryCommitImmediateEffect(
                1, 0, definition));
    }

    [TestCase(-1)]
    [TestCase(1)]
    public void InvalidSpecialSource_IsRejected(
        int sourceId)
    {
        EffectData definition =
            CreateDefinition(
                special: SpecialType.DigDeep);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryCommitImmediateEffect(
                1, sourceId, definition));
    }

    [Test]
    public void SameOwnerFinisherSource_IsRejected()
    {
        EffectData definition =
            CreateDefinition(
                finisher: FinisherType.Dazed);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryCommitImmediateEffect(
                1, 0, definition));
    }

    [Test]
    public void ImmediateActivation_CannotReusePersistentId()
    {
        EffectInstance previous =
            CreateSpecial(1, SpecialType.Flow);

        controller.TryApplyEffect(previous);

        EffectData definition =
            CreateDefinition(
                special: SpecialType.SecondWind);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryCommitImmediateEffect(
                1, 0, definition));

        Assert.AreSame(
            previous, controller.ActiveSpecial);
    }

    [Test]
    public void PersistentActivation_CannotReuseImmediateId()
    {
        EffectData definition =
            CreateDefinition(
                special: SpecialType.SecondWind);

        controller.TryCommitImmediateEffect(
            1, 0, definition);

        EffectInstance instance =
            CreateSpecial(1, SpecialType.Flow);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryApplyEffect(instance));

        Assert.IsNull(controller.ActiveSpecial);
    }

    [Test]
    public void DuplicateImmediate_CannotRemoveNewEffect()
    {
        EffectData definition =
            CreateDefinition(
                special: SpecialType.SecondWind);

        controller.TryCommitImmediateEffect(
            1, 0, definition);

        EffectInstance replacement =
            CreateSpecial(2, SpecialType.Flow);

        controller.TryApplyEffect(replacement);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryCommitImmediateEffect(
                1, 0, definition));

        Assert.AreSame(
            replacement, controller.ActiveSpecial);

        Assert.IsTrue(replacement.IsActive);
    }

    [Test]
    public void RemoveSpecial_PreservesFinisher()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Rocked);

        controller.TryApplyEffect(special);
        controller.TryApplyEffect(finisher);

        Assert.IsTrue(
            controller.TryRemoveEffect(special));

        Assert.IsTrue(special.IsExpired);
        Assert.IsNull(controller.ActiveSpecial);

        Assert.AreSame(
            finisher, controller.ActiveFinisher);
    }

    [Test]
    public void RemoveFinisher_PreservesSpecial()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Rocked);

        controller.TryApplyEffect(special);
        controller.TryApplyEffect(finisher);

        Assert.IsTrue(
            controller.TryRemoveEffect(finisher));

        Assert.IsTrue(finisher.IsExpired);
        Assert.IsNull(controller.ActiveFinisher);

        Assert.AreSame(
            special, controller.ActiveSpecial);
    }

    [Test]
    public void StaleRemoval_PreservesReplacement()
    {
        EffectInstance previous =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance replacement =
            CreateSpecial(2, SpecialType.Calculate);

        controller.TryApplyEffect(previous);
        controller.TryApplyEffect(replacement);

        Assert.IsFalse(
            controller.TryRemoveEffect(previous));

        Assert.AreSame(
            replacement, controller.ActiveSpecial);

        Assert.IsTrue(replacement.IsActive);
    }

    [Test]
    public void DifferentInstanceWithSameId_CannotRemoveEffect()
    {
        EffectInstance current =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance unrelated =
            CreateSpecial(1, SpecialType.Flow);

        controller.TryApplyEffect(current);

        Assert.IsFalse(
            controller.TryRemoveEffect(unrelated));

        Assert.AreSame(
            current, controller.ActiveSpecial);
    }

    [Test]
    public void IncorrectOwner_CannotRemoveEffect()
    {
        EffectInstance instance =
            CreateSpecial(
                1, SpecialType.Flow, ownerId: 1);

        Assert.IsFalse(
            controller.TryRemoveEffect(instance));
    }

    [Test]
    public void NullRemoval_IsRejected()
    {
        Assert.IsFalse(
            controller.TryRemoveEffect(null));
    }

    [Test]
    public void ExpiredStoredEffect_CanBeCleared()
    {
        EffectInstance instance =
            CreateSpecial(1, SpecialType.Flow);

        controller.TryApplyEffect(instance);

        instance.TryExpire();

        Assert.IsTrue(
            controller.TryRemoveEffect(instance));

        Assert.IsNull(controller.ActiveSpecial);
    }

    [Test]
    public void DuplicateRemoval_IsRejected()
    {
        EffectInstance instance =
            CreateSpecial(1, SpecialType.Flow);

        controller.TryApplyEffect(instance);

        Assert.IsTrue(
            controller.TryRemoveEffect(instance));

        Assert.IsFalse(
            controller.TryRemoveEffect(instance));
    }
}