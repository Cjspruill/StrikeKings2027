using System;
using NUnit.Framework;
using StrikeKings.Core;

public class ReactionChoiceTests
{
    [TestCase(0)]
    [TestCase(-1)]
    public void InvalidCardIdentity_IsRejected(int cardId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ReactionChoice(cardId));
    }

    [Test]
    public void InvalidChoiceType_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ReactionChoice(
                1,
                (FightOrFlightChoice)999));
    }

    [TestCase(FightOrFlightChoice.None)]
    [TestCase(FightOrFlightChoice.Fight)]
    [TestCase(FightOrFlightChoice.Flight)]
    public void ValidChoice_PreservesIdentity(
        FightOrFlightChoice choice)
    {
        var reaction =
            new ReactionChoice(15, choice);

        Assert.AreEqual(15, reaction.CardInstanceId);
        Assert.AreEqual(choice, reaction.Choice);
        Assert.IsTrue(reaction.IsValid);
    }

    [Test]
    public void DefaultChoice_IsInvalid()
    {
        Assert.IsFalse(default(ReactionChoice).IsValid);
    }

    [Test]
    public void EquivalentChoices_AreEqual()
    {
        var first = new ReactionChoice(15);
        var second = new ReactionChoice(15);

        Assert.AreEqual(first, second);
        Assert.IsTrue(first == second);

        Assert.AreEqual(
            first.GetHashCode(),
            second.GetHashCode());
    }

    [Test]
    public void DifferentCardInstances_AreNotEqual()
    {
        var first = new ReactionChoice(15);
        var second = new ReactionChoice(16);

        Assert.AreNotEqual(first, second);
        Assert.IsTrue(first != second);
    }

    [Test]
    public void FightAndFlight_AreDistinctChoices()
    {
        var fight = new ReactionChoice(
            15,
            FightOrFlightChoice.Fight);

        var flight = new ReactionChoice(
            15,
            FightOrFlightChoice.Flight);

        Assert.AreNotEqual(fight, flight);
    }
}