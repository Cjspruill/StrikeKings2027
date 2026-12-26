using System;
using NUnit.Framework;
using StrikeKings.Core;

public class AttackDefensiveDamageEvaluatorTests
{
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(5)]
    [TestCase(20)]
    [TestCase(int.MaxValue)]
    public void Evaluate_UnblockedContact_PreservesDamage(int damage)
    {
        var magnitude =
            AttackDamageMagnitudeEvaluator.Evaluate(damage);

        var result = AttackDefensiveDamageEvaluator.Evaluate(
            magnitude,
            AttackContactType.Contact);

        Assert.That(result.IsContact, Is.True);
        Assert.That(result.IsBlocked, Is.False);
        Assert.That(result.DefensiveReduction, Is.Zero);
        Assert.That(result.AppliedDefensiveReduction, Is.Zero);
        Assert.That(result.FinalDamage, Is.EqualTo(damage));
    }

    [TestCase(0, AttackContactType.Miss)]
    [TestCase(20, AttackContactType.Miss)]
    [TestCase(0, AttackContactType.ForcedMiss)]
    [TestCase(20, AttackContactType.ForcedMiss)]
    public void Evaluate_Miss_ProducesNoDamage(
        int damage,
        AttackContactType contactType)
    {
        var magnitude =
            AttackDamageMagnitudeEvaluator.Evaluate(damage);

        var result = AttackDefensiveDamageEvaluator.Evaluate(
            magnitude,
            contactType);

        Assert.That(result.IsContact, Is.False);
        Assert.That(result.IsBlocked, Is.False);
        Assert.That(result.FinalDamage, Is.Zero);
        Assert.That(result.AppliedDefensiveReduction, Is.Zero);

        Assert.That(
            result.DamageBeforeDefense,
            Is.EqualTo(damage));
    }

    [TestCase(0, AttackDamageReductionType.Block, 5, 0)]
    [TestCase(1, AttackDamageReductionType.Block, 5, 0)]
    [TestCase(5, AttackDamageReductionType.Block, 5, 0)]
    [TestCase(6, AttackDamageReductionType.Block, 5, 1)]
    [TestCase(20, AttackDamageReductionType.Block, 5, 15)]
    [TestCase(0, AttackDamageReductionType.PerfectBlock, 10, 0)]
    [TestCase(10, AttackDamageReductionType.PerfectBlock, 10, 0)]
    [TestCase(11, AttackDamageReductionType.PerfectBlock, 10, 1)]
    [TestCase(20, AttackDamageReductionType.PerfectBlock, 10, 10)]
    public void Evaluate_BlockedContact_AppliesCorrectReduction(
        int damage,
        AttackDamageReductionType reductionType,
        int expectedReduction,
        int expectedDamage)
    {
        var magnitude =
            AttackDamageMagnitudeEvaluator.Evaluate(damage);

        var result = AttackDefensiveDamageEvaluator.Evaluate(
            magnitude,
            AttackContactType.Blocked,
            reductionType);

        Assert.That(result.IsContact, Is.True);
        Assert.That(result.IsBlocked, Is.True);

        Assert.That(
            result.DefensiveReduction,
            Is.EqualTo(expectedReduction));

        Assert.That(
            result.AppliedDefensiveReduction,
            Is.EqualTo(damage - expectedDamage));

        Assert.That(
            result.FinalDamage,
            Is.EqualTo(expectedDamage));
    }

    [TestCase(AttackDamageReductionType.Block)]
    [TestCase(AttackDamageReductionType.PerfectBlock)]
    public void Evaluate_DefenseAfterMinimumDamage_AllowsZeroDamage(
        AttackDamageReductionType reductionType)
    {
        var magnitude = AttackDamageMagnitudeEvaluator.Evaluate(
            baseDamage: 1,
            halveDamage: true);

        Assert.That(magnitude.AppliedMinimumDamage, Is.True);
        Assert.That(magnitude.DamageBeforeDefense, Is.EqualTo(1));

        var result = AttackDefensiveDamageEvaluator.Evaluate(
            magnitude,
            AttackContactType.Blocked,
            reductionType);

        Assert.That(result.FinalDamage, Is.Zero);
        Assert.That(result.IsContact, Is.True);
    }

    [TestCase(
        AttackContactType.Contact,
        AttackDamageReductionType.Block)]
    [TestCase(
        AttackContactType.Contact,
        AttackDamageReductionType.PerfectBlock)]
    [TestCase(
        AttackContactType.Miss,
        AttackDamageReductionType.Block)]
    [TestCase(
        AttackContactType.ForcedMiss,
        AttackDamageReductionType.PerfectBlock)]
    [TestCase(
        AttackContactType.Blocked,
        AttackDamageReductionType.None)]
    public void Evaluate_IncompatibleContactAndReduction_Throws(
        AttackContactType contactType,
        AttackDamageReductionType reductionType)
    {
        var magnitude =
            AttackDamageMagnitudeEvaluator.Evaluate(10);

        Assert.Throws<ArgumentException>(
            () => AttackDefensiveDamageEvaluator.Evaluate(
                magnitude,
                contactType,
                reductionType));
    }

    [TestCase(AttackContactType.None)]
    [TestCase((AttackContactType)99)]
    public void Evaluate_InvalidContactType_Throws(
        AttackContactType contactType)
    {
        var magnitude =
            AttackDamageMagnitudeEvaluator.Evaluate(10);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => AttackDefensiveDamageEvaluator.Evaluate(
                magnitude,
                contactType));
    }

    [TestCase(-1)]
    [TestCase(3)]
    [TestCase(99)]
    public void Evaluate_InvalidReductionType_Throws(int reductionType)
    {
        var magnitude =
            AttackDamageMagnitudeEvaluator.Evaluate(10);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => AttackDefensiveDamageEvaluator.Evaluate(
                magnitude,
                AttackContactType.Blocked,
                (AttackDamageReductionType)reductionType));
    }

    [Test]
    public void Evaluate_LargeDamage_DoesNotOverflow()
    {
        var magnitude = AttackDamageMagnitudeEvaluator.Evaluate(
            int.MaxValue,
            int.MaxValue);

        var result = AttackDefensiveDamageEvaluator.Evaluate(
            magnitude,
            AttackContactType.Blocked,
            AttackDamageReductionType.PerfectBlock);

        Assert.That(
            result.FinalDamage,
            Is.EqualTo(4294967284L));
    }

    [Test]
    public void Evaluate_PreservesOriginalMagnitudeEvaluation()
    {
        var magnitude = AttackDamageMagnitudeEvaluator.Evaluate(
            baseDamage: 10,
            flatDamageModifier: 5,
            halveDamage: true);

        var result = AttackDefensiveDamageEvaluator.Evaluate(
            magnitude,
            AttackContactType.Blocked,
            AttackDamageReductionType.Block);

        Assert.That(result.Magnitude.BaseDamage, Is.EqualTo(10));
        Assert.That(result.Magnitude.FlatDamageModifier, Is.EqualTo(5));
        Assert.That(result.Magnitude.IsHalved, Is.True);
        Assert.That(result.DamageBeforeDefense, Is.EqualTo(7));
        Assert.That(result.FinalDamage, Is.EqualTo(2));
    }
}