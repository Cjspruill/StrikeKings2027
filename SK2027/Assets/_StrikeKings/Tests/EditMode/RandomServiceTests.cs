using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class RandomServiceTests
{
    [TestCase(0)]
    [TestCase(123)]
    [TestCase(-42)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Initialization_PreservesExistingSeedSequence(
        int seed)
    {
        var expectedSource = new Random(seed);

        int expectedOpening =
            expectedSource.Next(0, 2);

        var expectedFirstDeck =
            new Random(expectedSource.Next());

        var expectedSecondDeck =
            new Random(expectedSource.Next());

        var service = new RandomService(seed);

        Assert.AreEqual(seed, service.Seed);

        Assert.AreEqual(
            expectedOpening,
            service.OpeningPlayerIndex);

        for (int i = 0; i < 32; i++)
        {
            Assert.AreEqual(
                expectedFirstDeck.Next(),
                service.GetDeckRandom(0).Next());

            Assert.AreEqual(
                expectedSecondDeck.Next(),
                service.GetDeckRandom(1).Next());
        }
    }

    [TestCase(0)]
    [TestCase(123)]
    [TestCase(-456)]
    public void SameSeed_ReproducesAllStreams(int seed)
    {
        var first = new RandomService(seed);
        var second = new RandomService(seed);

        Assert.AreEqual(
            first.OpeningPlayerIndex,
            second.OpeningPlayerIndex);

        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(
                first.NextGameplay(1, 7),
                second.NextGameplay(1, 7));

            Assert.AreEqual(
                first.NextPlanning(0, 100),
                second.NextPlanning(0, 100));

            Assert.AreEqual(
                first.NextNonGameplay(0, 100),
                second.NextNonGameplay(0, 100));

            Assert.AreEqual(
                first.GetDeckRandom(0).Next(),
                second.GetDeckRandom(0).Next());

            Assert.AreEqual(
                first.GetDeckRandom(1).Next(),
                second.GetDeckRandom(1).Next());
        }
    }

    [Test]
    public void Gameplay_IsUnaffectedByOtherStreams()
    {
        var baseline = new RandomService(123);
        var service = new RandomService(123);

        for (int i = 0; i < 100; i++)
        {
            service.GetDeckRandom(0).Next();
            service.GetDeckRandom(1).Next();

            service.NextPlanning(0, 100);
            service.NextNonGameplay(0, 100);
        }

        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(
                baseline.NextGameplay(1, 7),
                service.NextGameplay(1, 7));
        }
    }

    [TestCase(0, 1)]
    [TestCase(1, 0)]
    public void DeckStreams_AreIndependent(
        int advancedIndex,
        int observedIndex)
    {
        var baseline = new RandomService(123);
        var service = new RandomService(123);

        for (int i = 0; i < 100; i++)
        {
            service.GetDeckRandom(
                advancedIndex).Next();
        }

        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(
                baseline.GetDeckRandom(
                    observedIndex).Next(),

                service.GetDeckRandom(
                    observedIndex).Next());
        }
    }

    [Test]
    public void PlanningAndNonGameplay_AreIndependent()
    {
        var baseline = new RandomService(123);
        var service = new RandomService(123);

        for (int i = 0; i < 100; i++)
        {
            service.NextNonGameplay(0, 100);
        }

        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(
                baseline.NextPlanning(0, 100),
                service.NextPlanning(0, 100));
        }
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void InvalidParticipantIndex_IsRejected(
        int participantIndex)
    {
        var service = new RandomService(123);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => service.GetDeckRandom(
                participantIndex));
    }

    [TestCase(0, 0)]
    [TestCase(10, 5)]
    public void InvalidRange_IsRejected(
        int minimum,
        int maximum)
    {
        var service = new RandomService(123);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => service.NextGameplay(
                minimum, maximum));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => service.NextPlanning(
                minimum, maximum));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => service.NextNonGameplay(
                minimum, maximum));
    }

    [Test]
    public void RandomValues_RespectRequestedRange()
    {
        var service = new RandomService(123);

        for (int i = 0; i < 1000; i++)
        {
            Assert.That(
                service.NextGameplay(1, 7),
                Is.InRange(1, 6));

            Assert.That(
                service.NextPlanning(0, 10),
                Is.InRange(0, 9));

            Assert.That(
                service.NextNonGameplay(-5, 5),
                Is.InRange(-5, 4));
        }
    }

    [Test]
    public void RejectedRange_DoesNotAdvanceGameplayStream()
    {
        var baseline = new RandomService(123);
        var service = new RandomService(123);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => service.NextGameplay(5, 5));

        Assert.AreEqual(
            baseline.NextGameplay(1, 7),
            service.NextGameplay(1, 7));
    }
}