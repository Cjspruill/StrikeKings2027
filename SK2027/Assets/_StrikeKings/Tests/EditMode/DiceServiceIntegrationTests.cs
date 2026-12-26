using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class DiceServiceIntegrationTests
    : MatchFoundationIntegrationFixture
{
    [TestCase(0)]
    [TestCase(123)]
    [TestCase(-456)]
    public void MatchDice_UsesAuthoritativeGameplayStream(
        int seed)
    {
        var baseline = new RandomService(seed);
        var controller = StartMatch(seed: seed);

        Assert.IsNotNull(controller.Dice);

        int expectedSingle =
            baseline.NextGameplay(1, 7);

        var single = controller.Dice.RollD6();

        Assert.AreEqual(
            expectedSingle,
            single.FirstDie);

        int expectedFirst =
            baseline.NextGameplay(1, 7);

        int expectedSecond =
            baseline.NextGameplay(1, 7);

        var pair = controller.Dice.RollTwoD6();

        Assert.AreEqual(
            expectedFirst,
            pair.FirstDie);

        Assert.AreEqual(
            expectedSecond,
            pair.SecondDie);

        // Confirm the Dice Service advanced the same
        // gameplay stream owned by this match.
        Assert.AreEqual(
            baseline.NextGameplay(0, 100),
            controller.Randomness.NextGameplay(0, 100));
    }

    [Test]
    public void IndependentMatches_OwnSeparateDiceServices()
    {
        var first = StartMatch(seed: 123);
        var second = StartMatch(seed: 123);

        var baseline = new DiceService(
            new RandomService(123));

        Assert.AreNotSame(
            first.Dice,
            second.Dice);

        for (int i = 0; i < 100; i++)
        {
            first.Dice.RollTwoD6();
        }

        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(
                baseline.RollD6().FirstDie,
                second.Dice.RollD6().FirstDie);
        }
    }

    [Test]
    public void DeckShuffling_DoesNotChangeDiceSequence()
    {
        var first = StartMatch(seed: 123);
        var second = StartMatch(seed: 123);

        for (int i = 0; i < 5; i++)
        {
            first.PlayerOne.Cards.Deck.Shuffle();
            first.PlayerTwo.Cards.Deck.Shuffle();
        }

        for (int i = 0; i < 100; i++)
        {
            var firstRoll =
                first.Dice.RollTwoD6();

            var secondRoll =
                second.Dice.RollTwoD6();

            Assert.AreEqual(
                firstRoll.FirstDie,
                secondRoll.FirstDie);

            Assert.AreEqual(
                firstRoll.SecondDie,
                secondRoll.SecondDie);
        }
    }

    [Test]
    public void MatchCreation_DoesNotConsumeGameplayRandomness()
    {
        var baseline = new RandomService(123);
        var controller = CreateMatch(seed: 123);

        Assert.AreEqual(
            baseline.NextGameplay(1, 7),
            controller.Dice.RollD6().FirstDie);
    }

    [Test]
    public void BorrowedParticipants_ReceiveMatchDiceService()
    {
        var settings = CreateSettings(
            "Abraxas",
            "Bones",
            MatchMode.PlayerVsAI,
            123);

        var zones = new CardZoneManager();

        using var playerOne = new PlayerState(
            4,
            settings.PlayerOneFighter,
            zones,
            new Random(100));

        using var playerTwo = new PlayerState(
            9,
            settings.PlayerTwoFighter,
            zones,
            new Random(200));

        using var controller =
            new MatchController(
                settings,
                playerOne,
                playerTwo);

        var baseline = new RandomService(123);

        Assert.IsNotNull(controller.Dice);
        Assert.IsFalse(controller.OwnsParticipants);

        Assert.AreEqual(
            baseline.NextGameplay(1, 7),
            controller.Dice.RollD6().FirstDie);
    }
}