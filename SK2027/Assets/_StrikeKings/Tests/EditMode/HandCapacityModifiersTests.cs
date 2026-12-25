using System;
using NUnit.Framework;
using StrikeKings.Core;

public class HandCapacityModifiersTests
{
    private HandCapacityModifiers modifiers;

    [SetUp]
    public void SetUp()
    {
        modifiers = new HandCapacityModifiers();
    }

    [Test]
    public void InitialState_HasNoModifiers()
    {
        Assert.AreEqual(0, modifiers.Count);
        Assert.AreEqual(0, modifiers.TotalModifier);
    }

    [Test]
    public void PositiveModifier_IncreasesCapacity()
    {
        modifiers.SetModifier("effect_a", 2);

        Assert.AreEqual(
            7,
            modifiers.CalculateEffectiveLimit(5));
    }

    [Test]
    public void NegativeModifier_ReducesCapacity()
    {
        modifiers.SetModifier("effect_a", -2);

        Assert.AreEqual(
            3,
            modifiers.CalculateEffectiveLimit(5));
    }

    [Test]
    public void MultipleModifiers_AreCombined()
    {
        modifiers.SetModifier("effect_a", -2);
        modifiers.SetModifier("effect_b", 1);
        modifiers.SetModifier("effect_c", -1);

        Assert.AreEqual(3, modifiers.Count);
        Assert.AreEqual(-2, modifiers.TotalModifier);

        Assert.AreEqual(
            3,
            modifiers.CalculateEffectiveLimit(5));
    }

    [Test]
    public void SameSource_ReplacesExistingModifier()
    {
        modifiers.SetModifier("effect_a", -1);
        modifiers.SetModifier("effect_a", -3);

        Assert.AreEqual(1, modifiers.Count);
        Assert.AreEqual(-3, modifiers.TotalModifier);
    }

    [Test]
    public void ZeroModifier_RemovesExistingSource()
    {
        modifiers.SetModifier("effect_a", -2);
        modifiers.SetModifier("effect_a", 0);

        Assert.AreEqual(0, modifiers.Count);
        Assert.AreEqual(0, modifiers.TotalModifier);

        Assert.IsFalse(
            modifiers.HasModifier("effect_a"));
    }

    [Test]
    public void ZeroModifier_DoesNotCreateSource()
    {
        modifiers.SetModifier("effect_a", 0);

        Assert.AreEqual(0, modifiers.Count);
    }

    [Test]
    public void RemoveModifier_RestoresCapacity()
    {
        modifiers.SetModifier("effect_a", -2);

        Assert.IsTrue(
            modifiers.RemoveModifier("effect_a"));

        Assert.AreEqual(
            5,
            modifiers.CalculateEffectiveLimit(5));
    }

    [Test]
    public void RemoveModifier_UnknownSource_ReturnsFalse()
    {
        Assert.IsFalse(
            modifiers.RemoveModifier("unknown"));
    }

    [Test]
    public void RemoveModifier_PreservesOtherSources()
    {
        modifiers.SetModifier("effect_a", -2);
        modifiers.SetModifier("effect_b", 1);

        modifiers.RemoveModifier("effect_a");

        Assert.AreEqual(1, modifiers.Count);
        Assert.AreEqual(1, modifiers.TotalModifier);
    }

    [Test]
    public void HasModifier_RecognizesExistingSource()
    {
        modifiers.SetModifier("effect_a", -2);

        Assert.IsTrue(
            modifiers.HasModifier("effect_a"));
    }

    [Test]
    public void TryGetModifier_ReturnsStoredAmount()
    {
        modifiers.SetModifier("effect_a", -2);

        Assert.IsTrue(
            modifiers.TryGetModifier(
                "effect_a",
                out int amount));

        Assert.AreEqual(-2, amount);
    }

    [Test]
    public void TryGetModifier_UnknownSource_ReturnsFalse()
    {
        Assert.IsFalse(
            modifiers.TryGetModifier(
                "unknown",
                out int amount));

        Assert.AreEqual(0, amount);
    }

    [Test]
    public void EffectiveLimit_CannotBecomeNegative()
    {
        modifiers.SetModifier("effect_a", -10);

        Assert.AreEqual(
            0,
            modifiers.CalculateEffectiveLimit(5));
    }

    [Test]
    public void EffectiveLimit_PreventsIntegerOverflow()
    {
        modifiers.SetModifier(
            "effect_a",
            int.MaxValue);

        modifiers.SetModifier(
            "effect_b",
            int.MaxValue);

        Assert.AreEqual(
            int.MaxValue,
            modifiers.CalculateEffectiveLimit(5));
    }

    [Test]
    public void EffectiveLimit_PreventsIntegerUnderflow()
    {
        modifiers.SetModifier(
            "effect_a",
            int.MinValue);

        modifiers.SetModifier(
            "effect_b",
            int.MinValue);

        Assert.AreEqual(
            0,
            modifiers.CalculateEffectiveLimit(5));
    }

    [Test]
    public void EffectiveLimit_RejectsNegativeBaseLimit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            modifiers.CalculateEffectiveLimit(-1));
    }

    [Test]
    public void Clear_RemovesAllModifiers()
    {
        modifiers.SetModifier("effect_a", -2);
        modifiers.SetModifier("effect_b", 1);

        modifiers.Clear();

        Assert.AreEqual(0, modifiers.Count);
        Assert.AreEqual(0, modifiers.TotalModifier);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void SetModifier_RejectsInvalidSource(
        string sourceId)
    {
        Assert.Throws<ArgumentException>(() =>
            modifiers.SetModifier(sourceId, -1));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void RemoveModifier_RejectsInvalidSource(
        string sourceId)
    {
        Assert.Throws<ArgumentException>(() =>
            modifiers.RemoveModifier(sourceId));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void HasModifier_RejectsInvalidSource(
        string sourceId)
    {
        Assert.Throws<ArgumentException>(() =>
            modifiers.HasModifier(sourceId));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void TryGetModifier_RejectsInvalidSource(
        string sourceId)
    {
        Assert.Throws<ArgumentException>(() =>
            modifiers.TryGetModifier(sourceId, out _));
    }
}