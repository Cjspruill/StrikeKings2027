using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class AccuracyRollEvaluatorTests
{
    [TestCase(1, 1, true)]
    [TestCase(3, 2, false)]
    [TestCase(3, 3, true)]
    [TestCase(3, 4, true)]
    [TestCase(5, 4, false)]
    [TestCase(5, 5, true)]
    [TestCase(5, 6, true)]
    public void AccuracyResult_ComparesRollAgainstThreshold(
        int threshold,
        int rollValue,
        bool expectedSuccess)
    {
        var evaluation =
            AccuracyThresholdEvaluator.Evaluate(
                threshold);

        var result = AccuracyRollEvaluator.Evaluate(
            evaluation,
            new DiceRollResult(rollValue));

        Assert.AreEqual(
            expectedSuccess,
            result.IsSuccessful);

        Assert.AreEqual(
            expectedSuccess
                ? AccuracyRollOutcome.Succeeded
                : AccuracyRollOutcome.Failed,
            result.Outcome);

        Assert.AreEqual(rollValue, result.RawRoll);
        Assert.AreEqual(rollValue, result.ModifiedRoll);

        Assert.IsTrue(result.WasRolled);
        Assert.IsFalse(result.WasBypassed);
    }

    [TestCase(3, 2, 1, 3L, true)]
    [TestCase(3, 1, 1, 2L, false)]
    [TestCase(3, 1, 2, 3L, true)]
    [TestCase(5, 3, 2, 5L, true)]
    [TestCase(5, 6, 1, 7L, true)]
    [TestCase(5, 6, -2, 4L, false)]
    [TestCase(5, 6, int.MaxValue, 2147483653L, true)]
    [TestCase(1, 1, int.MinValue, -2147483647L, false)]
    public void RollModifier_AffectsOnlyActualRoll(
        int threshold,
        int rollValue,
        int modifier,
        long expectedModifiedRoll,
        bool expectedSuccess)
    {
        var evaluation =
            AccuracyThresholdEvaluator.Evaluate(
                threshold);

        var result = AccuracyRollEvaluator.Evaluate(
            evaluation,
            new DiceRollResult(rollValue),
            modifier);

        Assert.AreEqual(
            expectedModifiedRoll,
            result.ModifiedRoll);

        Assert.AreEqual(
            expectedSuccess,
            result.IsSuccessful);

        Assert.AreEqual(
            modifier,
            result.AppliedRollModifier);

        Assert.AreEqual(
            threshold,
            result.Threshold.EffectiveThreshold);

        Assert.IsTrue(result.WasRolled);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void InherentZero_BypassesAndPreservesModifiers(
        int modifier)
    {
        var threshold =
            AccuracyThresholdEvaluator.Evaluate(0);

        var result = AccuracyRollEvaluator.Evaluate(
            threshold,
            rollModifier: modifier);

        Assert.AreEqual(
            AccuracyRollOutcome.Bypassed,
            result.Outcome);

        Assert.IsTrue(result.IsSuccessful);
        Assert.IsTrue(result.WasBypassed);
        Assert.IsFalse(result.WasRolled);

        Assert.IsNull(result.RawRoll);
        Assert.IsNull(result.ModifiedRoll);

        Assert.AreEqual(
            modifier,
            result.RequestedRollModifier);

        Assert.AreEqual(
            0,
            result.AppliedRollModifier);
    }

    [Test]
    public void EffectiveZero_BypassesRolling()
    {
        var threshold =
            AccuracyThresholdEvaluator.Evaluate(
                1,
                0,
                new AttackLinkEvaluation(
                    AttackLinkOutcome.StandardLink));

        var result = AccuracyRollEvaluator.Evaluate(
            threshold,
            rollModifier: 2);

        Assert.IsFalse(
            result.Threshold.IsInherentZero);

        Assert.IsTrue(result.IsSuccessful);
        Assert.IsTrue(result.WasBypassed);

        Assert.AreEqual(
            0,
            result.AppliedRollModifier);

        Assert.IsFalse(result.WasRolled);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ZeroThreshold_RejectsSuppliedRoll(
        bool effectiveZero)
    {
        var threshold = effectiveZero
            ? AccuracyThresholdEvaluator.Evaluate(
                1, -1)
            : AccuracyThresholdEvaluator.Evaluate(0);

        Assert.Throws<ArgumentException>(() =>
            AccuracyRollEvaluator.Evaluate(
                threshold,
                new DiceRollResult(3)));
    }

    [Test]
    public void NonZeroThreshold_RequiresRoll()
    {
        var threshold =
            AccuracyThresholdEvaluator.Evaluate(3);

        Assert.Throws<ArgumentNullException>(() =>
            AccuracyRollEvaluator.Evaluate(
                threshold));
    }

    [Test]
    public void OrdinaryAccuracy_RejectsDoubleRoll()
    {
        var threshold =
            AccuracyThresholdEvaluator.Evaluate(3);

        Assert.Throws<ArgumentException>(() =>
            AccuracyRollEvaluator.Evaluate(
                threshold,
                new DiceRollResult(4, 5)));
    }

    [TestCase(-1)]
    [TestCase(6)]
    public void InvalidEffectiveThreshold_IsRejected(
        int value)
    {
        var threshold =
            new AccuracyThresholdEvaluation(
                1, 0, 0, value);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AccuracyRollEvaluator.Evaluate(
                threshold,
                new DiceRollResult(3)));
    }

    [Test]
    public void RollEvaluation_PreservesThresholdEvidence()
    {
        var threshold =
            AccuracyThresholdEvaluator.Evaluate(
                5,
                1,
                new AttackLinkEvaluation(
                    AttackLinkOutcome.StandardLink));

        var roll = new DiceRollResult(4);

        var result = AccuracyRollEvaluator.Evaluate(
            threshold,
            roll,
            1);

        Assert.AreSame(roll, result.Roll);

        Assert.AreEqual(
            5,
            result.Threshold.BaseThreshold);

        Assert.AreEqual(
            1,
            result.Threshold.ThresholdModifier);

        Assert.AreEqual(
            -1,
            result.Threshold.LinkModifier);

        Assert.AreEqual(
            5,
            result.Threshold.EffectiveThreshold);

        Assert.IsTrue(result.IsSuccessful);
    }
}