using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class RandomServiceIntegrationTests
    : MatchFoundationIntegrationFixture
{
    [TestCase(0, 0)]
    [TestCase(123, 0)]
    [TestCase(-456, 0)]
    [TestCase(123, 10)]
    public void Factory_PreservesSeededStartup(
        int seed,
        int advanceCount)
    {
        var settings = CreateSettings(
            "Abraxas",
            "Bones",
            MatchMode.PlayerVsAI,
            seed);

        using var controller =
            MatchController.Create(settings);

        // Reconstruct the original Phase 6 seed sequence.
        var seedSource = new Random(seed);

        int expectedOpening =
            seedSource.Next(0, 2);

        var firstRandom =
            new Random(seedSource.Next());

        var secondRandom =
            new Random(seedSource.Next());

        // Verify the actual decks use the match-owned
        // random streams.
        for (int i = 0; i < advanceCount; i++)
        {
            controller.Randomness.GetDeckRandom(0).Next();
            firstRandom.Next();
        }

        var zones = new CardZoneManager();

        using var legacyOne = new PlayerState(
            MatchController.DefaultPlayerOneId,
            settings.PlayerOneFighter,
            zones,
            firstRandom);

        using var legacyTwo = new PlayerState(
            MatchController.DefaultPlayerTwoId,
            settings.PlayerTwoFighter,
            zones,
            secondRandom);

        using var legacyController =
            new MatchController(
                settings,
                legacyOne,
                legacyTwo);

        Assert.IsTrue(
            controller.InitializeMatch().Success);

        Assert.IsTrue(
            legacyController.InitializeMatch().Success);

        Assert.AreEqual(
            seed,
            controller.Randomness.Seed);

        Assert.AreEqual(
            expectedOpening,
            controller.OpeningPlayer.PlayerId);

        Assert.AreEqual(
            legacyController.OpeningPlayer.PlayerId,
            controller.OpeningPlayer.PlayerId);

        CollectionAssert.AreEqual(
            GetOrderedDeckIds(legacyOne),
            GetOrderedDeckIds(controller.PlayerOne));

        CollectionAssert.AreEqual(
            GetOrderedDeckIds(legacyTwo),
            GetOrderedDeckIds(controller.PlayerTwo));

        CollectionAssert.AreEqual(
            GetHandIds(legacyOne),
            GetHandIds(controller.PlayerOne));

        CollectionAssert.AreEqual(
            GetHandIds(legacyTwo),
            GetHandIds(controller.PlayerTwo));
    }

    [TestCase(0)]
    [TestCase(123)]
    [TestCase(-456)]
    public void Initialization_DoesNotAdvanceOtherStreams(
        int seed)
    {
        var baseline = new RandomService(seed);

        var controller = StartMatch(seed: seed);

        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(
                baseline.NextGameplay(1, 7),
                controller.Randomness.NextGameplay(1, 7));

            Assert.AreEqual(
                baseline.NextPlanning(0, 100),
                controller.Randomness.NextPlanning(0, 100));

            Assert.AreEqual(
                baseline.NextNonGameplay(0, 100),
                controller.Randomness.NextNonGameplay(0, 100));
        }
    }

    [Test]
    public void IndependentMatches_DoNotShareRandomService()
    {
        var first = StartMatch(seed: 123);
        var second = StartMatch(seed: 123);

        var baseline = new RandomService(123);

        Assert.AreNotSame(
            first.Randomness,
            second.Randomness);

        for (int i = 0; i < 100; i++)
        {
            first.Randomness.NextGameplay(1, 7);
            first.Randomness.NextPlanning(0, 100);
        }

        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(
                baseline.NextGameplay(1, 7),
                second.Randomness.NextGameplay(1, 7));
        }
    }
}