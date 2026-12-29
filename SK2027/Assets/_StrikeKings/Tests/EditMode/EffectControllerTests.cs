using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectControllerTests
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
                UnityEngine.Object.DestroyImmediate(definition);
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

    private EffectInstance CreateSpecial(
        int id,
        SpecialType special,
        int ownerId = 0,
        int turn = 3,
        int round = 2)
    {
        return new EffectInstance(
            id,
            ownerId,
            ownerId,
            CreateDefinition(special: special),
            turn,
            round);
    }

    private EffectInstance CreateFinisher(
        int id,
        FinisherType finisher,
        int ownerId = 0,
        int turn = 3,
        int round = 2)
    {
        int sourceId = ownerId == 0 ? 1 : 0;

        return new EffectInstance(
            id,
            sourceId,
            ownerId,
            CreateDefinition(finisher: finisher),
            turn,
            round);
    }

    [Test]
    public void InvalidOwner_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new EffectController(-1));
    }

    [Test]
    public void NewController_HasEmptySlots()
    {
        Assert.AreEqual(0, controller.OwnerId);
        Assert.IsNull(controller.ActiveSpecial);
        Assert.IsNull(controller.ActiveFinisher);
        Assert.IsFalse(controller.HasActiveSpecial);
        Assert.IsFalse(controller.HasActiveFinisher);
        Assert.AreEqual(0, controller.ActiveEffectCount);
    }

    [Test]
    public void ApplySpecial_FillsSpecialSlot()
    {
        EffectInstance instance =
            CreateSpecial(1, SpecialType.Flow);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            controller.TryApplyEffect(instance));

        Assert.AreSame(
            instance, controller.ActiveSpecial);

        Assert.IsNull(controller.ActiveFinisher);
        Assert.AreEqual(1, controller.ActiveEffectCount);
    }

    [Test]
    public void ApplyFinisher_FillsFinisherSlot()
    {
        EffectInstance instance =
            CreateFinisher(1, FinisherType.Rocked);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            controller.TryApplyEffect(instance));

        Assert.AreSame(
            instance, controller.ActiveFinisher);

        Assert.IsNull(controller.ActiveSpecial);
        Assert.AreEqual(1, controller.ActiveEffectCount);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void IndependentGroups_Coexist(
        bool specialFirst)
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Rocked);

        if (specialFirst)
        {
            controller.TryApplyEffect(special);
            controller.TryApplyEffect(finisher);
        }
        else
        {
            controller.TryApplyEffect(finisher);
            controller.TryApplyEffect(special);
        }

        Assert.AreSame(
            special, controller.ActiveSpecial);

        Assert.AreSame(
            finisher, controller.ActiveFinisher);

        Assert.IsTrue(special.IsActive);
        Assert.IsTrue(finisher.IsActive);

        Assert.AreEqual(
            2, controller.ActiveEffectCount);
    }

    [Test]
    public void SameSpecial_RefreshesEffect()
    {
        EffectInstance first =
            CreateSpecial(1, SpecialType.Calculate);

        EffectInstance second =
            CreateSpecial(2, SpecialType.Calculate);

        controller.TryApplyEffect(first);

        Assert.IsTrue(
            first.TryBindLifetimeTurn(0, 3));

        Assert.IsTrue(
            first.TryConsumeSingleUse());

        Assert.AreEqual(
            EffectSlotChangeOutcome.Refreshed,
            controller.TryApplyEffect(second));

        Assert.IsTrue(first.IsExpired);
        Assert.IsTrue(second.IsActive);

        Assert.IsFalse(
            second.HasConsumedSingleUse);

        Assert.IsTrue(
            second.HasRemainingSingleUse);

        Assert.AreSame(
            second, controller.ActiveSpecial);

        Assert.AreEqual(
            1, controller.ActiveEffectCount);
    }

    [Test]
    public void SameFinisher_RefreshesEffect()
    {
        EffectInstance first =
            CreateFinisher(1, FinisherType.Rocked);

        EffectInstance second =
            CreateFinisher(
                2,
                FinisherType.Rocked,
                turn: 5,
                round: 3);

        controller.TryApplyEffect(first);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Refreshed,
            controller.TryApplyEffect(second));

        Assert.IsTrue(first.IsExpired);

        Assert.AreSame(
            second, controller.ActiveFinisher);

        Assert.IsNull(second.BoundTurnNumber);
    }

    [Test]
    public void DifferentSpecial_ReplacesEffect()
    {
        EffectInstance first =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance second =
            CreateSpecial(2, SpecialType.Calculate);

        controller.TryApplyEffect(first);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Replaced,
            controller.TryApplyEffect(second));

        Assert.IsTrue(first.IsExpired);

        Assert.AreSame(
            second, controller.ActiveSpecial);

        Assert.AreEqual(
            1, controller.ActiveEffectCount);
    }

    [Test]
    public void DifferentFinisher_ReplacesEffect()
    {
        EffectInstance first =
            CreateFinisher(1, FinisherType.Rocked);

        EffectInstance second =
            CreateFinisher(2, FinisherType.Staggered);

        controller.TryApplyEffect(first);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Replaced,
            controller.TryApplyEffect(second));

        Assert.IsTrue(first.IsExpired);

        Assert.AreSame(
            second, controller.ActiveFinisher);
    }

    [Test]
    public void SpecialReplacement_PreservesFinisher()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Rocked);

        EffectInstance replacement =
            CreateSpecial(3, SpecialType.Calculate);

        controller.TryApplyEffect(special);
        controller.TryApplyEffect(finisher);
        controller.TryApplyEffect(replacement);

        Assert.AreSame(
            finisher, controller.ActiveFinisher);

        Assert.IsTrue(finisher.IsActive);
        Assert.IsTrue(special.IsExpired);

        Assert.AreSame(
            replacement, controller.ActiveSpecial);
    }

    [Test]
    public void FinisherReplacement_PreservesSpecial()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Rocked);

        EffectInstance replacement =
            CreateFinisher(3, FinisherType.Staggered);

        controller.TryApplyEffect(special);
        controller.TryApplyEffect(finisher);
        controller.TryApplyEffect(replacement);

        Assert.AreSame(
            special, controller.ActiveSpecial);

        Assert.IsTrue(special.IsActive);
        Assert.IsTrue(finisher.IsExpired);

        Assert.AreSame(
            replacement, controller.ActiveFinisher);
    }

    [Test]
    public void NullInstance_IsRejected()
    {
        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryApplyEffect(null));

        Assert.AreEqual(0, controller.ActiveEffectCount);
    }

    [Test]
    public void IncorrectOwner_IsRejected()
    {
        EffectInstance instance =
            CreateSpecial(
                1, SpecialType.Flow, ownerId: 1);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryApplyEffect(instance));

        Assert.IsTrue(instance.IsActive);
        Assert.AreEqual(0, controller.ActiveEffectCount);
    }

    [Test]
    public void ExpiredInstance_IsRejected()
    {
        EffectInstance instance =
            CreateSpecial(1, SpecialType.Flow);

        instance.TryExpire();

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryApplyEffect(instance));
    }

    [Test]
    public void ConsumedInstance_IsRejected()
    {
        EffectInstance instance =
            CreateSpecial(1, SpecialType.Calculate);

        instance.TryBindLifetimeTurn(0, 3);
        instance.TryConsumeSingleUse();

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryApplyEffect(instance));
    }

    [Test]
    public void DuplicateApplication_IsRejected()
    {
        EffectInstance instance =
            CreateSpecial(1, SpecialType.Flow);

        controller.TryApplyEffect(instance);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryApplyEffect(instance));

        Assert.AreSame(
            instance, controller.ActiveSpecial);

        Assert.IsTrue(instance.IsActive);
    }

    [Test]
    public void DuplicateInstanceId_IsRejectedAcrossGroups()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance finisher =
            CreateFinisher(1, FinisherType.Rocked);

        controller.TryApplyEffect(special);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryApplyEffect(finisher));

        Assert.IsNull(controller.ActiveFinisher);

        Assert.AreSame(
            special, controller.ActiveSpecial);
    }

    [Test]
    public void PreviouslyAcceptedId_CannotBeReused()
    {
        EffectInstance first =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance replacement =
            CreateSpecial(2, SpecialType.Calculate);

        EffectInstance duplicate =
            CreateSpecial(1, SpecialType.BurnOut);

        controller.TryApplyEffect(first);
        controller.TryApplyEffect(replacement);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            controller.TryApplyEffect(duplicate));

        Assert.AreSame(
            replacement, controller.ActiveSpecial);
    }

    [Test]
    public void ExpiredSlot_IsNotReportedAsActive()
    {
        EffectInstance instance =
            CreateSpecial(1, SpecialType.Flow);

        controller.TryApplyEffect(instance);
        instance.TryExpire();

        Assert.IsNull(controller.ActiveSpecial);
        Assert.IsFalse(controller.HasActiveSpecial);
        Assert.AreEqual(0, controller.ActiveEffectCount);
    }

    [TestCase(EffectGroup.None)]
    [TestCase((EffectGroup)999)]
    public void UnsupportedGroup_ReturnsNull(
        EffectGroup group)
    {
        Assert.IsNull(
            controller.GetActiveEffect(group));
    }
}