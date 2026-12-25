using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class DurabilitySystemTests
{
    private FighterData definition;
    private FighterInstance fighter;
    private DurabilitySystem durability;

    [SetUp]
    public void SetUp()
    {
        definition =
            ScriptableObject.CreateInstance<FighterData>();

        var serialized = new SerializedObject(definition);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        fighter = new FighterInstance(0, definition);

        durability = new DurabilitySystem(fighter);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(definition);
    }

    [Test]
    public void Constructor_RejectsNullFighter()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DurabilitySystem(null));
    }

    [Test]
    public void Constructor_RejectsInvalidDurability()
    {
        var serialized = new SerializedObject(definition);

        serialized.FindProperty("startingDurability")
            .intValue = 0;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        Assert.Throws<ArgumentException>(() =>
            new DurabilitySystem(fighter));
    }

    [Test]
    public void InitialState_UsesFighterDefinition()
    {
        Assert.AreEqual(0, durability.OwnerId);
        Assert.AreEqual(55, durability.MaxDurability);
        Assert.AreEqual(55, durability.CurrentDurability);
        Assert.AreEqual(1f, durability.DurabilityPercentage);
        Assert.IsTrue(durability.IsActive);
        Assert.IsTrue(durability.IsAtMaximum);
    }

    [Test]
    public void ApplyDamage_ReducesDurability()
    {
        int applied = durability.ApplyDamage(10);

        Assert.AreEqual(10, applied);
        Assert.AreEqual(45, durability.CurrentDurability);
        Assert.IsTrue(durability.IsActive);
    }

    [Test]
    public void ApplyDamage_ZeroDoesNotChangeState()
    {
        Assert.AreEqual(0, durability.ApplyDamage(0));
        Assert.AreEqual(55, durability.CurrentDurability);
        Assert.IsTrue(durability.IsActive);
    }

    [Test]
    public void ApplyDamage_RejectsNegativeAmount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            durability.ApplyDamage(-1));
    }

    [TestCase(55)]
    [TestCase(100)]
    public void LethalDamage_EstablishesPendingDefeat(
        int amount)
    {
        int applied = durability.ApplyDamage(amount);

        Assert.AreEqual(55, applied);
        Assert.AreEqual(0, durability.CurrentDurability);
        Assert.IsTrue(durability.IsDefeatPending);
        Assert.IsFalse(durability.IsDefeated);
        Assert.IsFalse(durability.IsActive);
    }

    [Test]
    public void RestoreDurability_RecoversDamage()
    {
        durability.ApplyDamage(20);

        int restored = durability.RestoreDurability(10);

        Assert.AreEqual(10, restored);
        Assert.AreEqual(45, durability.CurrentDurability);
    }

    [Test]
    public void RestoreDurability_CapsAtMaximum()
    {
        durability.ApplyDamage(5);

        int restored = durability.RestoreDurability(20);

        Assert.AreEqual(5, restored);
        Assert.AreEqual(55, durability.CurrentDurability);
        Assert.IsTrue(durability.IsAtMaximum);
    }

    [Test]
    public void RestoreDurability_AtMaximumReturnsZero()
    {
        Assert.AreEqual(
            0,
            durability.RestoreDurability(10));
    }

    [Test]
    public void RestoreDurability_RejectsNegativeAmount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            durability.RestoreDurability(-1));
    }

    [Test]
    public void RestoreDurability_CannotPreventDefeat()
    {
        durability.ApplyDamage(55);

        Assert.AreEqual(
            0,
            durability.RestoreDurability(10));

        Assert.IsTrue(durability.IsDefeatPending);
        Assert.AreEqual(0, durability.CurrentDurability);
    }

    [Test]
    public void TryPreventDefeat_RestoresActiveState()
    {
        durability.ApplyDamage(55);

        Assert.IsTrue(
            durability.TryPreventDefeat(5));

        Assert.AreEqual(5, durability.CurrentDurability);
        Assert.IsTrue(durability.IsActive);
    }

    [Test]
    public void TryPreventDefeat_RejectsActiveFighter()
    {
        durability.ApplyDamage(10);

        Assert.IsFalse(
            durability.TryPreventDefeat(5));

        Assert.AreEqual(45, durability.CurrentDurability);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(56)]
    public void TryPreventDefeat_RejectsInvalidValue(
        int value)
    {
        durability.ApplyDamage(55);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            durability.TryPreventDefeat(value));

        Assert.IsTrue(durability.IsDefeatPending);
    }

    [Test]
    public void Prevention_SupportsMultipleAuthorizations()
    {
        durability.ApplyDamage(55);

        Assert.IsTrue(
            durability.TryPreventDefeat(5));

        durability.ApplyDamage(10);

        Assert.IsTrue(
            durability.TryPreventDefeat(5));

        Assert.AreEqual(5, durability.CurrentDurability);
        Assert.IsTrue(durability.IsActive);
    }

    [Test]
    public void TryFinalizeDefeat_SealsPendingDefeat()
    {
        durability.ApplyDamage(55);

        Assert.IsTrue(
            durability.TryFinalizeDefeat());

        Assert.IsTrue(durability.IsDefeated);
        Assert.IsFalse(durability.IsDefeatPending);
    }

    [Test]
    public void TryFinalizeDefeat_RejectsActiveFighter()
    {
        Assert.IsFalse(
            durability.TryFinalizeDefeat());

        Assert.IsTrue(durability.IsActive);
    }

    [Test]
    public void TerminalDefeat_CannotBeReversed()
    {
        durability.ApplyDamage(55);
        durability.TryFinalizeDefeat();

        Assert.IsFalse(
            durability.TryPreventDefeat(5));

        Assert.AreEqual(
            0,
            durability.RestoreDurability(20));

        Assert.IsTrue(durability.IsDefeated);
        Assert.AreEqual(0, durability.CurrentDurability);
    }

    [Test]
    public void TerminalDefeat_CannotReceiveFurtherDamage()
    {
        durability.ApplyDamage(55);
        durability.TryFinalizeDefeat();

        Assert.AreEqual(
            0,
            durability.ApplyDamage(10));

        Assert.IsTrue(durability.IsDefeated);
    }

    [Test]
    public void TryFinalizeDefeat_CannotFinalizeTwice()
    {
        durability.ApplyDamage(55);

        Assert.IsTrue(
            durability.TryFinalizeDefeat());

        Assert.IsFalse(
            durability.TryFinalizeDefeat());
    }

    [Test]
    public void DurabilityPercentage_IsNormalized()
    {
        durability.ApplyDamage(20);

        Assert.AreEqual(
            35f / 55f,
            durability.DurabilityPercentage,
            0.0001f);
    }

    [Test]
    public void MissingDurability_ReflectsCurrentDamage()
    {
        durability.ApplyDamage(20);

        Assert.AreEqual(
            20,
            durability.MissingDurability);
    }

    [Test]
    public void Instances_MaintainIndependentDurability()
    {
        var opponent =
            new FighterInstance(1, definition);

        var opponentDurability =
            new DurabilitySystem(opponent);

        durability.ApplyDamage(20);

        Assert.AreEqual(
            35,
            durability.CurrentDurability);

        Assert.AreEqual(
            55,
            opponentDurability.CurrentDurability);

        Assert.AreEqual(
            55,
            definition.StartingDurability);
    }
}