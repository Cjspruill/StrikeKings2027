using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class AccuracyThresholdEvaluatorTests
{
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    public void UnmodifiedThreshold_PreservesBaseValue(
        int baseThreshold)
    {
        var result =
            AccuracyThresholdEvaluator.Evaluate(
                baseThreshold);

        Assert.AreEqual(
            baseThreshold,
            result.BaseThreshold);

        Assert.AreEqual(
            baseThreshold,
            result.EffectiveThreshold);

        Assert.AreEqual(
            baseThreshold == 0,
            result.BypassesRoll);

        Assert.AreEqual(
            baseThreshold == 0,
            result.IsInherentZero);
    }

    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(5)]
    [TestCase(int.MaxValue)]
    public void InherentZero_AlwaysBypassesRolling(
        int modifier)
    {
        var result =
            AccuracyThresholdEvaluator.Evaluate(
                0,
                modifier);

        Assert.IsTrue(result.IsInherentZero);
        Assert.IsTrue(result.BypassesRoll);

        Assert.AreEqual(
            0,
            result.EffectiveThreshold);

        Assert.AreEqual(
            modifier,
            result.ThresholdModifier);
    }

    [TestCase(3, 1, 4)]
    [TestCase(5, 1, 5)]
    [TestCase(1, -1, 0)]
    [TestCase(2, -10, 0)]
    [TestCase(6, 0, 5)]
    [TestCase(6, -2, 4)]
    [TestCase(int.MaxValue, int.MaxValue, 5)]
    [TestCase(1, int.MinValue, 0)]
    public void ModifiedThreshold_AppliesApprovedLimits(
        int baseThreshold,
        int modifier,
        int expectedThreshold)
    {
        var result =
            AccuracyThresholdEvaluator.Evaluate(
                baseThreshold,
                modifier);

        Assert.AreEqual(
            expectedThreshold,
            result.EffectiveThreshold);

        Assert.AreEqual(
            expectedThreshold == 0,
            result.BypassesRoll);

        Assert.IsFalse(result.IsInherentZero);
    }

    [TestCase(
        3, 0, AttackLinkOutcome.StandardLink, 2)]
    [TestCase(
        5, 1, AttackLinkOutcome.StandardLink, 5)]
    [TestCase(
        1, 0, AttackLinkOutcome.StandardLink, 0)]
    [TestCase(
        1, 1, AttackLinkOutcome.StandardLink, 1)]
    [TestCase(
        3, 0, AttackLinkOutcome.BurnOutLink, 2)]
    [TestCase(
        1, 0, AttackLinkOutcome.BurnOutLink, 0)]
    public void LinkedThreshold_AppliesSingleReduction(
        int baseThreshold,
        int modifier,
        AttackLinkOutcome linkOutcome,
        int expectedThreshold)
    {
        var link =
            new AttackLinkEvaluation(linkOutcome);

        var result =
            AccuracyThresholdEvaluator.Evaluate(
                baseThreshold,
                modifier,
                link);

        Assert.AreEqual(
            expectedThreshold,
            result.EffectiveThreshold);

        Assert.AreEqual(-1, result.LinkModifier);

        Assert.AreEqual(
            expectedThreshold == 0,
            result.BypassesRoll);
    }

    [TestCase(AttackLinkOutcome.NoPendingAttempt)]
    [TestCase(AttackLinkOutcome.FirstAttempt)]
    [TestCase(AttackLinkOutcome.ChainUnavailable)]
    [TestCase(AttackLinkOutcome.Stunned)]
    [TestCase(AttackLinkOutcome.TierMismatch)]
    public void UnlinkedOutcome_ProvidesNoReduction(
        AttackLinkOutcome outcome)
    {
        var result =
            AccuracyThresholdEvaluator.Evaluate(
                3,
                0,
                new AttackLinkEvaluation(outcome));

        Assert.AreEqual(
            3,
            result.EffectiveThreshold);

        Assert.AreEqual(0, result.LinkModifier);
        Assert.IsFalse(result.BypassesRoll);
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void NegativeBaseThreshold_IsRejected(
        int baseThreshold)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => AccuracyThresholdEvaluator.Evaluate(
                baseThreshold));
    }

    [TestCase(AttackLinkOutcome.StandardLink)]
    [TestCase(AttackLinkOutcome.BurnOutLink)]
    public void InherentZero_BypassesLinkedModifiedThreshold(
        AttackLinkOutcome outcome)
    {
        var result =
            AccuracyThresholdEvaluator.Evaluate(
                0,
                5,
                new AttackLinkEvaluation(outcome));

        Assert.IsTrue(result.IsInherentZero);
        Assert.IsTrue(result.BypassesRoll);

        Assert.AreEqual(
            0,
            result.EffectiveThreshold);
    }
}