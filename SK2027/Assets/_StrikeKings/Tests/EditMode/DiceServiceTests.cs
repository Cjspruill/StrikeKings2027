using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class DiceServiceTests
{
    [Test]
    public void Constructor_RejectsNullRandomService()
    {
        Assert.Throws<ArgumentNullException>(
            () => new DiceService(null));
    }

    [TestCase(0)]
    [TestCase(123)]
    [TestCase(-456)]
    public void RollD6_ConsumesExactlyOneGameplayValue(
        int seed)
    {
        var baseline = new RandomService(seed);
        var randomness = new RandomService(seed);

        var service = new DiceService(randomness);

        int expected = baseline.NextGameplay(1, 7);

        var result = service.RollD6();

        Assert.AreEqual(expected, result.FirstDie);
        Assert.IsNull(result.SecondDie);
        Assert.AreEqual(1, result.DiceCount);
        Assert.IsFalse(result.IsDoubleRoll);
        Assert.IsFalse(result.HasMatchingDice);

        Assert.AreEqual(
            baseline.NextGameplay(1, 7),
            randomness.NextGameplay(1, 7));
    }

    [TestCase(0)]
    [TestCase(123)]
    [TestCase(-456)]
    public void RollTwoD6_ConsumesExactlyTwoGameplayValues(
        int seed)
    {
        var baseline = new RandomService(seed);
        var randomness = new RandomService(seed);

        var service = new DiceService(randomness);

        int expectedFirst =
            baseline.NextGameplay(1, 7);

        int expectedSecond =
            baseline.NextGameplay(1, 7);

        var result = service.RollTwoD6();

        Assert.AreEqual(
            expectedFirst,
            result.FirstDie);

        Assert.AreEqual(
            expectedSecond,
            result.SecondDie);

        Assert.AreEqual(2, result.DiceCount);
        Assert.IsTrue(result.IsDoubleRoll);

        Assert.AreEqual(
            expectedFirst == expectedSecond,
            result.HasMatchingDice);

        Assert.AreEqual(
            baseline.NextGameplay(1, 7),
            randomness.NextGameplay(1, 7));
    }

    [Test]
    public void RepeatedRolls_RespectD6Range()
    {
        var service = new DiceService(
            new RandomService(123));

        for (int i = 0; i < 1000; i++)
        {
            var single = service.RollD6();
            var pair = service.RollTwoD6();

            Assert.That(
                single.FirstDie,
                Is.InRange(1, 6));

            Assert.That(
                pair.FirstDie,
                Is.InRange(1, 6));

            Assert.That(
                pair.SecondDie.Value,
                Is.InRange(1, 6));
        }
    }

    [TestCase(0)]
    [TestCase(123)]
    [TestCase(-456)]
    public void SameSeed_ReproducesMixedRollSequence(
        int seed)
    {
        var first = new DiceService(
            new RandomService(seed));

        var second = new DiceService(
            new RandomService(seed));

        for (int i = 0; i < 100; i++)
        {
            var firstSingle = first.RollD6();
            var secondSingle = second.RollD6();

            Assert.AreEqual(
                firstSingle.FirstDie,
                secondSingle.FirstDie);

            var firstPair = first.RollTwoD6();
            var secondPair = second.RollTwoD6();

            Assert.AreEqual(
                firstPair.FirstDie,
                secondPair.FirstDie);

            Assert.AreEqual(
                firstPair.SecondDie,
                secondPair.SecondDie);
        }
    }

    [Test]
    public void Rolls_DoNotAdvanceOtherRandomStreams()
    {
        var baseline = new RandomService(123);
        var randomness = new RandomService(123);

        var service = new DiceService(randomness);

        for (int i = 0; i < 100; i++)
        {
            service.RollD6();
            service.RollTwoD6();
        }

        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(
                baseline.GetDeckRandom(0).Next(),
                randomness.GetDeckRandom(0).Next());

            Assert.AreEqual(
                baseline.GetDeckRandom(1).Next(),
                randomness.GetDeckRandom(1).Next());

            Assert.AreEqual(
                baseline.NextPlanning(0, 100),
                randomness.NextPlanning(0, 100));

            Assert.AreEqual(
                baseline.NextNonGameplay(0, 100),
                randomness.NextNonGameplay(0, 100));
        }
    }

    [TestCase(0)]
    [TestCase(7)]
    public void DiceResult_RejectsInvalidFirstDie(
        int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new DiceRollResult(value));
    }

    [TestCase(0)]
    [TestCase(7)]
    public void DiceResult_RejectsInvalidSecondDie(
        int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new DiceRollResult(1, value));
    }

    [TestCase(1, 1, true)]
    [TestCase(6, 6, true)]
    [TestCase(1, 6, false)]
    [TestCase(6, 1, false)]
    public void DiceResult_ClassifiesMatchingDice(
        int firstDie,
        int secondDie,
        bool expected)
    {
        var result = new DiceRollResult(
            firstDie,
            secondDie);

        Assert.AreEqual(
            expected,
            result.HasMatchingDice);
    }
}