using System;
using NUnit.Framework;
using StrikeKings.Core;

public class DeckRefreshGameplayEventPayloadTests
{
    private static DeckRefreshGameplayEventPayload Create(
        int cardsRecycled = 30,
        int energySpent = 1,
        int durabilityLost = 0)
    {
        return new DeckRefreshGameplayEventPayload(
            cardsRecycled,
            energySpent,
            durabilityLost);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create(
            cardsRecycled: 30,
            energySpent: 1,
            durabilityLost: 0);

        Assert.That(
            payload.CardsRecycled,
            Is.EqualTo(30));

        Assert.That(
            payload.EnergySpent,
            Is.EqualTo(1));

        Assert.That(
            payload.DurabilityLost,
            Is.Zero);
    }

    [TestCase(1)]
    [TestCase(30)]
    [TestCase(90)]
    [TestCase(int.MaxValue)]
    public void Constructor_AcceptsPositiveCardCount(
        int count)
    {
        Assert.That(
            Create(cardsRecycled: count).CardsRecycled,
            Is.EqualTo(count));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsInvalidCardCount(
        int count)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(cardsRecycled: count));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("cardsRecycled"));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(10)]
    [TestCase(int.MaxValue)]
    public void Constructor_AcceptsNonNegativeEnergyCost(
        int cost)
    {
        Assert.That(
            Create(energySpent: cost).EnergySpent,
            Is.EqualTo(cost));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeEnergyCost(
        int cost)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(energySpent: cost));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("energySpent"));
    }

    [TestCase(0)]
    [TestCase(5)]
    [TestCase(10)]
    [TestCase(int.MaxValue)]
    public void Constructor_AcceptsNonNegativeDurabilityCost(
        int cost)
    {
        Assert.That(
            Create(durabilityLost: cost).DurabilityLost,
            Is.EqualTo(cost));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeDurabilityCost(
        int cost)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(durabilityLost: cost));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("durabilityLost"));
    }

    [Test]
    public void Constructor_SupportsEnergyPaidRefresh()
    {
        var payload = Create(
            energySpent: 1,
            durabilityLost: 0);

        Assert.That(payload.EnergySpent, Is.EqualTo(1));
        Assert.That(payload.DurabilityLost, Is.Zero);
    }

    [Test]
    public void Constructor_SupportsDurabilityPaidRefresh()
    {
        var payload = Create(
            energySpent: 0,
            durabilityLost: 5);

        Assert.That(payload.EnergySpent, Is.Zero);
        Assert.That(payload.DurabilityLost, Is.EqualTo(5));
    }

    [Test]
    public void Constructor_AllowsZeroActualResourceChanges()
    {
        var payload = Create(
            energySpent: 0,
            durabilityLost: 0);

        Assert.That(payload.EnergySpent, Is.Zero);
        Assert.That(payload.DurabilityLost, Is.Zero);
    }

    [Test]
    public void Constructor_DoesNotEnforceGameplayCostRules()
    {
        var payload = Create(
            energySpent: 2,
            durabilityLost: 3);

        Assert.That(payload.EnergySpent, Is.EqualTo(2));
        Assert.That(payload.DurabilityLost, Is.EqualTo(3));
    }

    [Test]
    public void SeparatePayloads_PreserveIndependentValues()
    {
        var first = Create(
            cardsRecycled: 30,
            energySpent: 1,
            durabilityLost: 0);

        var second = Create(
            cardsRecycled: 15,
            energySpent: 0,
            durabilityLost: 5);

        Assert.That(
            first.CardsRecycled,
            Is.EqualTo(30));

        Assert.That(
            second.CardsRecycled,
            Is.EqualTo(15));

        Assert.That(first.EnergySpent, Is.EqualTo(1));
        Assert.That(second.DurabilityLost, Is.EqualTo(5));
    }

    [Test]
    public void Payload_CanBeReferencedThroughBaseContract()
    {
        GameplayEventPayload payload = Create();

        Assert.That(
            payload,
            Is.TypeOf<DeckRefreshGameplayEventPayload>());
    }
}