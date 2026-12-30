using System;
using NUnit.Framework;
using StrikeKings.Core;

public class CardGameplayEventPayloadTests
{
    private static CardGameplayEventPayload Create(
        string cardId = "TestCard",
        long cardInstanceId = 1)
    {
        return new CardGameplayEventPayload(
            cardId,
            cardInstanceId);
    }

    [Test]
    public void Constructor_PreservesProperties()
    {
        var payload = Create(
            cardId: "Card001",
            cardInstanceId: 42);

        Assert.That(
            payload.CardId,
            Is.EqualTo("Card001"));

        Assert.That(
            payload.CardInstanceId,
            Is.EqualTo(42L));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    [TestCase("\n")]
    public void Constructor_RejectsInvalidCardId(
        string cardId)
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                Create(cardId: cardId));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("cardId"));
    }

    [TestCase("Card001")]
    [TestCase("Attack_01")]
    [TestCase("Special_01")]
    [TestCase("Finisher_01")]
    [TestCase("Energy_01")]
    public void Constructor_PreservesCardId(
        string cardId)
    {
        Assert.That(
            Create(cardId: cardId).CardId,
            Is.EqualTo(cardId));
    }

    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(int.MaxValue)]
    [TestCase(long.MaxValue)]
    public void Constructor_AcceptsPositiveInstanceId(
        long instanceId)
    {
        Assert.That(
            Create(cardInstanceId: instanceId)
                .CardInstanceId,
            Is.EqualTo(instanceId));
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidInstanceId(
        long instanceId)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(cardInstanceId: instanceId));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("cardInstanceId"));
    }

    [Test]
    public void Constructor_PreservesIdentifierCasing()
    {
        var first = Create(cardId: "CardA");
        var second = Create(cardId: "carda");

        Assert.That(
            first.CardId,
            Is.Not.EqualTo(second.CardId));
    }

    [Test]
    public void SeparateInstances_CanShareCardDefinition()
    {
        var first = Create(
            cardId: "CardA",
            cardInstanceId: 1);

        var second = Create(
            cardId: "CardA",
            cardInstanceId: 2);

        Assert.That(
            first.CardId,
            Is.EqualTo(second.CardId));

        Assert.That(
            first.CardInstanceId,
            Is.Not.EqualTo(second.CardInstanceId));
    }

    [Test]
    public void SeparatePayloads_CanDescribeSameInstance()
    {
        var first = Create(
            cardId: "CardA",
            cardInstanceId: 1);

        var second = Create(
            cardId: "CardA",
            cardInstanceId: 1);

        Assert.That(first, Is.Not.SameAs(second));

        Assert.That(
            first.CardId,
            Is.EqualTo(second.CardId));

        Assert.That(
            first.CardInstanceId,
            Is.EqualTo(second.CardInstanceId));
    }

    [Test]
    public void Payload_CanBeReferencedThroughBaseContract()
    {
        GameplayEventPayload payload = Create();

        Assert.That(
            payload,
            Is.TypeOf<CardGameplayEventPayload>());
    }
}