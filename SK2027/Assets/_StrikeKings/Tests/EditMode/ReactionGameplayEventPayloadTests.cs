using System;
using NUnit.Framework;
using StrikeKings.Core;

public class ReactionGameplayEventPayloadTests
{
    private static ReactionGameplayEventPayload Create(
        long windowId = 1,
        long reactionId = 1,
        string reactionType = "TestReaction",
        string cardId = null,
        long? cardInstanceId = null)
    {
        return new ReactionGameplayEventPayload(
            windowId,
            reactionId,
            reactionType,
            cardId,
            cardInstanceId);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create(
            10, 20, "Block", "Special04", 30);

        Assert.That(
            payload.ReactionWindowId,
            Is.EqualTo(10L));

        Assert.That(
            payload.ReactionId,
            Is.EqualTo(20L));

        Assert.That(
            payload.ReactionType,
            Is.EqualTo("Block"));

        Assert.That(
            payload.CardId,
            Is.EqualTo("Special04"));

        Assert.That(
            payload.CardInstanceId,
            Is.EqualTo(30L));

        Assert.That(payload.HasCard, Is.True);
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidWindowId(long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(windowId: id));
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidReactionId(long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(reactionId: id));
    }

    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue)]
    public void Constructor_AcceptsPositiveReactionId(
        long id)
    {
        Assert.That(
            Create(reactionId: id).ReactionId,
            Is.EqualTo(id));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    public void Constructor_RejectsInvalidReactionType(
        string type)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(reactionType: type));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    public void Constructor_RejectsBlankCardId(string id)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(
                cardId: id,
                cardInstanceId: 1));
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidCardInstanceId(
        long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(
                cardId: "CardA",
                cardInstanceId: id));
    }

    [Test]
    public void Constructor_RejectsCardWithoutInstance()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(cardId: "CardA"));
    }

    [Test]
    public void Constructor_RejectsInstanceWithoutCard()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(cardInstanceId: 1));
    }

    [Test]
    public void Constructor_AllowsCardlessReaction()
    {
        var payload = Create();

        Assert.That(payload.CardId, Is.Null);
        Assert.That(payload.CardInstanceId, Is.Null);
        Assert.That(payload.HasCard, Is.False);
    }

    [TestCase("Block")]
    [TestCase("Evade")]
    [TestCase("PerfectBlock")]
    public void Constructor_PreservesReactionType(
        string type)
    {
        Assert.That(
            Create(reactionType: type).ReactionType,
            Is.EqualTo(type));
    }

    [Test]
    public void MultipleReactions_CanShareWindow()
    {
        var first = Create(
            windowId: 1,
            reactionId: 1);

        var second = Create(
            windowId: 1,
            reactionId: 2);

        Assert.That(
            first.ReactionWindowId,
            Is.EqualTo(second.ReactionWindowId));

        Assert.That(
            first.ReactionId,
            Is.Not.EqualTo(second.ReactionId));
    }

    [Test]
    public void SeparatePayloads_CanDescribeSameReaction()
    {
        var first = Create();
        var second = Create();

        Assert.That(first, Is.Not.SameAs(second));

        Assert.That(
            first.ReactionId,
            Is.EqualTo(second.ReactionId));
    }

    [Test]
    public void Constructor_AcceptsMaximumIdentifiers()
    {
        var payload = Create(
            windowId: long.MaxValue,
            reactionId: long.MaxValue,
            cardId: "CardA",
            cardInstanceId: long.MaxValue);

        Assert.That(
            payload.ReactionWindowId,
            Is.EqualTo(long.MaxValue));

        Assert.That(
            payload.ReactionId,
            Is.EqualTo(long.MaxValue));

        Assert.That(
            payload.CardInstanceId,
            Is.EqualTo(long.MaxValue));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type = typeof(ReactionGameplayEventPayload);

        Assert.That(type.IsSealed, Is.True);

        foreach (var property in type.GetProperties())
            Assert.That(property.CanWrite, Is.False);
    }

    [Test]
    public void Payload_InheritsBaseContract()
    {
        GameplayEventPayload payload = Create();

        Assert.That(
            payload,
            Is.TypeOf<ReactionGameplayEventPayload>());
    }
}