using System;
using NUnit.Framework;
using StrikeKings.Core;

public class AttackDamageMagnitudeEvaluatorTests
{
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(5)]
    [TestCase(20)]
    [TestCase(int.MaxValue)]
    public void Evaluate_UnmodifiedDamage_PreservesBaseDamage(
        int baseDamage)
    {
        var result =
            AttackDamageMagnitudeEvaluator.Evaluate(baseDamage);

        Assert.That(result.BaseDamage, Is.EqualTo(baseDamage));

        Assert.That(
            result.DamageAfterFlatModifiers,
            Is.EqualTo(baseDamage));

        Assert.That(
            result.DamageAfterMultiplier,
            Is.EqualTo(baseDamage));

        Assert.That(
            result.DamageBeforeDefense,
            Is.EqualTo(baseDamage));

        Assert.That(result.IsHalved, Is.False);
        Assert.That(result.AppliedMinimumDamage, Is.False);
    }

    [TestCase(10, 5, 15L)]
    [TestCase(10, -5, 5L)]
    [TestCase(3, -10, 0L)]
    [TestCase(0, 5, 5L)]
    [TestCase(0, -5, 0L)]
    [TestCase(int.MaxValue, int.MaxValue, 4294967294L)]
    public void Evaluate_FlatModifier_CalculatesNonNegativeDamage(
        int baseDamage,
        int modifier,
        long expectedDamage)
    {
        var result = AttackDamageMagnitudeEvaluator.Evaluate(
            baseDamage,
            modifier);

        Assert.That(
            result.FlatDamageModifier,
            Is.EqualTo(modifier));

        Assert.That(
            result.DamageAfterFlatModifiers,
            Is.EqualTo(expectedDamage));

        Assert.That(
            result.DamageBeforeDefense,
            Is.EqualTo(expectedDamage));
    }

    [TestCase(10, 0, 10L, 5L, 5L, false)]
    [TestCase(9, 0, 9L, 4L, 4L, false)]
    [TestCase(1, 0, 1L, 0L, 1L, true)]
    [TestCase(0, 0, 0L, 0L, 0L, false)]
    [TestCase(5, 5, 10L, 5L, 5L, false)]
    [TestCase(8, -5, 3L, 1L, 1L, false)]
    [TestCase(3, -3, 0L, 0L, 0L, false)]
    [TestCase(0, 1, 1L, 0L, 1L, true)]
    [TestCase(
        int.MaxValue,
        int.MaxValue,
        4294967294L,
        2147483647L,
        2147483647L,
        false)]
    public void Evaluate_HalvedDamage_RespectsCalculationOrder(
        int baseDamage,
        int modifier,
        long expectedAfterFlat,
        long expectedAfterMultiplier,
        long expectedBeforeDefense,
        bool expectedMinimumApplied)
    {
        var result = AttackDamageMagnitudeEvaluator.Evaluate(
            baseDamage,
            modifier,
            halveDamage: true);

        Assert.That(result.IsHalved, Is.True);

        Assert.That(
            result.DamageAfterFlatModifiers,
            Is.EqualTo(expectedAfterFlat));

        Assert.That(
            result.DamageAfterMultiplier,
            Is.EqualTo(expectedAfterMultiplier));

        Assert.That(
            result.DamageBeforeDefense,
            Is.EqualTo(expectedBeforeDefense));

        Assert.That(
            result.AppliedMinimumDamage,
            Is.EqualTo(expectedMinimumApplied));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Evaluate_NegativeBaseDamage_Throws(
        int baseDamage)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => AttackDamageMagnitudeEvaluator.Evaluate(
                baseDamage));
    }

    [Test]
    public void Evaluate_PreservesOriginalInputs()
    {
        var result = AttackDamageMagnitudeEvaluator.Evaluate(
            baseDamage: 7,
            flatDamageModifier: 5,
            halveDamage: true);

        Assert.That(result.BaseDamage, Is.EqualTo(7));
        Assert.That(result.FlatDamageModifier, Is.EqualTo(5));
        Assert.That(result.IsHalved, Is.True);
        Assert.That(result.DamageBeforeDefense, Is.EqualTo(6));
    }
}