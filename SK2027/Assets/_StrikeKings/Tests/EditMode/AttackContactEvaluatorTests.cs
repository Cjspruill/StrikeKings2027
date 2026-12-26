using System;
using NUnit.Framework;
using StrikeKings.Core;

public class AttackContactEvaluatorTests
{
    private static AccuracyRollEvaluation CreateAccuracy(
        AccuracyRollOutcome outcome)
    {
        switch (outcome)
        {
            case AccuracyRollOutcome.Bypassed:
                return AccuracyRollEvaluator.Evaluate(
                    AccuracyThresholdEvaluator.Evaluate(0));

            case AccuracyRollOutcome.Succeeded:
                return AccuracyRollEvaluator.Evaluate(
                    AccuracyThresholdEvaluator.Evaluate(3),
                    new DiceRollResult(6));

            case AccuracyRollOutcome.Failed:
                return AccuracyRollEvaluator.Evaluate(
                    AccuracyThresholdEvaluator.Evaluate(5),
                    new DiceRollResult(1));

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(outcome));
        }
    }

    [TestCase(AccuracyRollOutcome.Bypassed)]
    [TestCase(AccuracyRollOutcome.Succeeded)]
    public void Evaluate_SuccessWithoutDefense_ProducesContact(
        AccuracyRollOutcome outcome)
    {
        var accuracy = CreateAccuracy(outcome);

        var result = AttackContactEvaluator.Evaluate(accuracy);

        Assert.That(
            result.ContactType,
            Is.EqualTo(AttackContactType.Contact));

        Assert.That(result.IsContact, Is.True);
        Assert.That(result.IsMiss, Is.False);
        Assert.That(result.IsBlocked, Is.False);
        Assert.That(result.IsForcedMiss, Is.False);

        Assert.That(
            result.DamageReductionType,
            Is.EqualTo(AttackDamageReductionType.None));
    }

    [Test]
    public void Evaluate_FailedAccuracy_ProducesMiss()
    {
        var result = AttackContactEvaluator.Evaluate(
            CreateAccuracy(AccuracyRollOutcome.Failed));

        Assert.That(
            result.ContactType,
            Is.EqualTo(AttackContactType.Miss));

        Assert.That(result.IsMiss, Is.True);
        Assert.That(result.IsContact, Is.False);
        Assert.That(result.IsForcedMiss, Is.False);
        Assert.That(result.IsBlocked, Is.False);

        Assert.That(
            result.DamageReductionType,
            Is.EqualTo(AttackDamageReductionType.None));
    }

    [TestCase(
        AccuracyRollOutcome.Bypassed,
        AttackDefenseReaction.Evade)]
    [TestCase(
        AccuracyRollOutcome.Bypassed,
        AttackDefenseReaction.SideStep)]
    [TestCase(
        AccuracyRollOutcome.Succeeded,
        AttackDefenseReaction.Evade)]
    [TestCase(
        AccuracyRollOutcome.Succeeded,
        AttackDefenseReaction.SideStep)]
    public void Evaluate_AvoidanceReaction_ProducesForcedMiss(
        AccuracyRollOutcome accuracyOutcome,
        AttackDefenseReaction reaction)
    {
        var result = AttackContactEvaluator.Evaluate(
            CreateAccuracy(accuracyOutcome),
            reaction);

        Assert.That(
            result.ContactType,
            Is.EqualTo(AttackContactType.ForcedMiss));

        Assert.That(result.DefenseReaction, Is.EqualTo(reaction));
        Assert.That(result.IsMiss, Is.True);
        Assert.That(result.IsForcedMiss, Is.True);
        Assert.That(result.IsContact, Is.False);
        Assert.That(result.IsBlocked, Is.False);

        Assert.That(
            result.DamageReductionType,
            Is.EqualTo(AttackDamageReductionType.None));
    }

    [TestCase(
        AccuracyRollOutcome.Bypassed,
        AttackDefenseReaction.Block,
        AttackDamageReductionType.Block)]
    [TestCase(
        AccuracyRollOutcome.Bypassed,
        AttackDefenseReaction.PerfectBlock,
        AttackDamageReductionType.PerfectBlock)]
    [TestCase(
        AccuracyRollOutcome.Succeeded,
        AttackDefenseReaction.Block,
        AttackDamageReductionType.Block)]
    [TestCase(
        AccuracyRollOutcome.Succeeded,
        AttackDefenseReaction.PerfectBlock,
        AttackDamageReductionType.PerfectBlock)]
    public void Evaluate_BlockingReaction_PreservesContact(
        AccuracyRollOutcome accuracyOutcome,
        AttackDefenseReaction reaction,
        AttackDamageReductionType expectedReduction)
    {
        var result = AttackContactEvaluator.Evaluate(
            CreateAccuracy(accuracyOutcome),
            reaction);

        Assert.That(
            result.ContactType,
            Is.EqualTo(AttackContactType.Blocked));

        Assert.That(result.IsContact, Is.True);
        Assert.That(result.IsBlocked, Is.True);
        Assert.That(result.IsMiss, Is.False);
        Assert.That(result.IsForcedMiss, Is.False);

        Assert.That(
            result.DamageReductionType,
            Is.EqualTo(expectedReduction));
    }

    [TestCase(AttackDefenseReaction.Evade)]
    [TestCase(AttackDefenseReaction.SideStep)]
    [TestCase(AttackDefenseReaction.Block)]
    [TestCase(AttackDefenseReaction.PerfectBlock)]
    public void Evaluate_FailedAccuracyWithAppliedReaction_Throws(
        AttackDefenseReaction reaction)
    {
        var accuracy = CreateAccuracy(
            AccuracyRollOutcome.Failed);

        Assert.Throws<ArgumentException>(
            () => AttackContactEvaluator.Evaluate(
                accuracy,
                reaction));
    }

    [TestCase(-1)]
    [TestCase(5)]
    [TestCase(99)]
    public void Evaluate_InvalidDefenseReaction_Throws(int reaction)
    {
        var accuracy = CreateAccuracy(
            AccuracyRollOutcome.Succeeded);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => AttackContactEvaluator.Evaluate(
                accuracy,
                (AttackDefenseReaction)reaction));
    }

    [Test]
    public void Evaluate_NullAccuracy_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => AttackContactEvaluator.Evaluate(null));
    }

    [Test]
    public void Evaluate_PreservesOriginalAccuracyEvidence()
    {
        var accuracy = CreateAccuracy(
            AccuracyRollOutcome.Succeeded);

        var result = AttackContactEvaluator.Evaluate(
            accuracy,
            AttackDefenseReaction.Evade);

        Assert.That(result.Accuracy, Is.SameAs(accuracy));
        Assert.That(result.Accuracy.IsSuccessful, Is.True);
        Assert.That(result.IsForcedMiss, Is.True);
    }

    [TestCase(AttackDefenseReaction.None, 15)]
    [TestCase(AttackDefenseReaction.Evade, 0)]
    [TestCase(AttackDefenseReaction.SideStep, 0)]
    [TestCase(AttackDefenseReaction.Block, 10)]
    [TestCase(AttackDefenseReaction.PerfectBlock, 5)]
    public void Evaluate_ProducesCompatibleDamageEvaluation(
        AttackDefenseReaction reaction,
        int expectedDamage)
    {
        var contact = AttackContactEvaluator.Evaluate(
            CreateAccuracy(AccuracyRollOutcome.Succeeded),
            reaction);

        var magnitude =
            AttackDamageMagnitudeEvaluator.Evaluate(15);

        var damage = AttackDefensiveDamageEvaluator.Evaluate(
            magnitude,
            contact.ContactType,
            contact.DamageReductionType);

        Assert.That(
            damage.FinalDamage,
            Is.EqualTo(expectedDamage));

        Assert.That(
            damage.IsContact,
            Is.EqualTo(contact.IsContact));
    }
}