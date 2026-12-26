using System;
using NUnit.Framework;
using StrikeKings.Core;

public class AccuracyResolverTests
{
    private const int Seed = 12345;

    private DiceService dice;
    private DiceService referenceDice;
    private AccuracyResolver resolver;

    [SetUp]
    public void SetUp()
    {
        dice = new DiceService(new RandomService(Seed));

        referenceDice =
            new DiceService(new RandomService(Seed));

        resolver = new AccuracyResolver(dice);
    }

    [Test]
    public void Constructor_NullDice_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AccuracyResolver(null));
    }

    [TestCase(0, 0, AttackLinkOutcome.FirstAttempt)]
    [TestCase(0, 100, AttackLinkOutcome.StandardLink)]
    [TestCase(1, 0, AttackLinkOutcome.StandardLink)]
    [TestCase(2, -2, AttackLinkOutcome.FirstAttempt)]
    [TestCase(3, -2, AttackLinkOutcome.BurnOutLink)]
    public void Resolve_ZeroThreshold_BypassesWithoutAdvancingRandomness(
        int baseThreshold,
        int thresholdModifier,
        AttackLinkOutcome linkOutcome)
    {
        var link = new AttackLinkEvaluation(linkOutcome);

        AccuracyRollEvaluation result = resolver.Resolve(
            baseThreshold,
            thresholdModifier,
            link,
            rollModifier: 1);

        Assert.That(result.Threshold.EffectiveThreshold, Is.Zero);
        Assert.That(result.WasBypassed, Is.True);
        Assert.That(result.WasRolled, Is.False);
        Assert.That(result.IsSuccessful, Is.True);
        Assert.That(result.Roll, Is.Null);
        Assert.That(result.RawRoll, Is.Null);
        Assert.That(result.ModifiedRoll, Is.Null);
        Assert.That(result.AppliedRollModifier, Is.Zero);

        Assert.That(
            dice.RollD6().FirstDie,
            Is.EqualTo(referenceDice.RollD6().FirstDie));
    }

    [TestCase(1, 0, AttackLinkOutcome.FirstAttempt, 1)]
    [TestCase(5, 0, AttackLinkOutcome.FirstAttempt, 5)]
    [TestCase(4, 1, AttackLinkOutcome.StandardLink, 4)]
    [TestCase(4, 10, AttackLinkOutcome.StandardLink, 5)]
    [TestCase(2, 0, AttackLinkOutcome.BurnOutLink, 1)]
    [TestCase(4, -1, AttackLinkOutcome.StandardLink, 2)]
    public void Resolve_PositiveThreshold_RollsExactlyOnce(
        int baseThreshold,
        int thresholdModifier,
        AttackLinkOutcome linkOutcome,
        int expectedThreshold)
    {
        var link = new AttackLinkEvaluation(linkOutcome);

        int expectedRoll = referenceDice.RollD6().FirstDie;

        AccuracyRollEvaluation result = resolver.Resolve(
            baseThreshold,
            thresholdModifier,
            link);

        Assert.That(
            result.Threshold.EffectiveThreshold,
            Is.EqualTo(expectedThreshold));

        Assert.That(result.WasRolled, Is.True);
        Assert.That(result.WasBypassed, Is.False);
        Assert.That(result.RawRoll, Is.EqualTo(expectedRoll));
        Assert.That(result.Roll.DiceCount, Is.EqualTo(1));

        Assert.That(
            result.IsSuccessful,
            Is.EqualTo(expectedRoll >= expectedThreshold));

        Assert.That(
            dice.RollD6().FirstDie,
            Is.EqualTo(referenceDice.RollD6().FirstDie));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(-1)]
    [TestCase(int.MaxValue)]
    [TestCase(int.MinValue)]
    public void Resolve_RollModifier_AppliesOnlyToRolledValue(
        int rollModifier)
    {
        int expectedRawRoll = referenceDice.RollD6().FirstDie;

        long expectedModifiedRoll =
            (long)expectedRawRoll + rollModifier;

        AccuracyRollEvaluation result = resolver.Resolve(
            baseThreshold: 3,
            rollModifier: rollModifier);

        Assert.That(
            result.Threshold.EffectiveThreshold,
            Is.EqualTo(3));

        Assert.That(
            result.RawRoll,
            Is.EqualTo(expectedRawRoll));

        Assert.That(
            result.AppliedRollModifier,
            Is.EqualTo(rollModifier));

        Assert.That(
            result.ModifiedRoll,
            Is.EqualTo(expectedModifiedRoll));

        Assert.That(
            result.IsSuccessful,
            Is.EqualTo(expectedModifiedRoll >= 3));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Resolve_InvalidBaseThreshold_DoesNotAdvanceRandomness(
        int baseThreshold)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => resolver.Resolve(baseThreshold));

        Assert.That(
            dice.RollD6().FirstDie,
            Is.EqualTo(referenceDice.RollD6().FirstDie));
    }

    [Test]
    public void Resolve_SameSeed_ProducesIdenticalResults()
    {
        var secondResolver = new AccuracyResolver(
            new DiceService(new RandomService(Seed)));

        for (int i = 0; i < 25; i++)
        {
            AccuracyRollEvaluation first = resolver.Resolve(4);

            AccuracyRollEvaluation second =
                secondResolver.Resolve(4);

            Assert.That(first.RawRoll, Is.EqualTo(second.RawRoll));
            Assert.That(first.Outcome, Is.EqualTo(second.Outcome));
        }
    }

    [Test]
    public void Resolve_InterleavedBypasses_DoNotChangeRollSequence()
    {
        for (int i = 0; i < 25; i++)
        {
            resolver.Resolve(0);
            resolver.Resolve(1, thresholdModifier: -1);

            AccuracyRollEvaluation result = resolver.Resolve(3);

            Assert.That(
                result.RawRoll,
                Is.EqualTo(referenceDice.RollD6().FirstDie));
        }
    }

    [Test]
    public void Resolve_LargePositiveModifier_GuaranteesAccuracySuccess()
    {
        AccuracyRollEvaluation result = resolver.Resolve(
            baseThreshold: 5,
            rollModifier: 5);

        Assert.That(result.WasRolled, Is.True);
        Assert.That(result.IsSuccessful, Is.True);
        Assert.That(result.Outcome, Is.EqualTo(
            AccuracyRollOutcome.Succeeded));
    }

    [Test]
    public void Resolve_LargeNegativeModifier_GuaranteesAccuracyFailure()
    {
        AccuracyRollEvaluation result = resolver.Resolve(
            baseThreshold: 1,
            rollModifier: -6);

        Assert.That(result.WasRolled, Is.True);
        Assert.That(result.IsSuccessful, Is.False);
        Assert.That(result.Outcome, Is.EqualTo(
            AccuracyRollOutcome.Failed));
    }

    [Test]
    public void Resolve_IsNotPublic()
    {
        Assert.That(
            typeof(AccuracyResolver).GetMethod("Resolve"),
            Is.Null);
    }
}