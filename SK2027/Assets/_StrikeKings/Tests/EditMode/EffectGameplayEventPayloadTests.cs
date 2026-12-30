using System;
using NUnit.Framework;
using StrikeKings.Core;

public class EffectGameplayEventPayloadTests
{
    private static EffectGameplayEventPayload Create(
        string effectId = "TestEffect",
        long effectInstanceId = 1,
        string sourceCardId = null,
        long? sourceCardInstanceId = null)
    {
        return new EffectGameplayEventPayload(
            effectId,
            effectInstanceId,
            sourceCardId,
            sourceCardInstanceId);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create(
            "Staggered", 10, "Finisher01", 20);

        Assert.That(
            payload.EffectId,
            Is.EqualTo("Staggered"));

        Assert.That(
            payload.EffectInstanceId,
            Is.EqualTo(10L));

        Assert.That(
            payload.SourceCardId,
            Is.EqualTo("Finisher01"));

        Assert.That(
            payload.SourceCardInstanceId,
            Is.EqualTo(20L));

        Assert.That(payload.HasSourceCard, Is.True);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    public void Constructor_RejectsInvalidEffectId(
        string id)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(effectId: id));
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidEffectInstanceId(
        long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(effectInstanceId: id));
    }

    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue)]
    public void Constructor_AcceptsPositiveEffectInstanceId(
        long id)
    {
        Assert.That(
            Create(effectInstanceId: id).EffectInstanceId,
            Is.EqualTo(id));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    public void Constructor_RejectsBlankSourceCardId(
        string id)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(
                sourceCardId: id,
                sourceCardInstanceId: 1));
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidSourceInstanceId(
        long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(
                sourceCardId: "CardA",
                sourceCardInstanceId: id));
    }

    [Test]
    public void Constructor_RejectsSourceCardWithoutInstance()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(sourceCardId: "CardA"));
    }

    [Test]
    public void Constructor_RejectsInstanceWithoutSourceCard()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(sourceCardInstanceId: 1));
    }

    [Test]
    public void Constructor_AllowsNoSourceCard()
    {
        var payload = Create();

        Assert.That(payload.SourceCardId, Is.Null);
        Assert.That(payload.SourceCardInstanceId, Is.Null);
        Assert.That(payload.HasSourceCard, Is.False);
    }

    [TestCase("Staggered")]
    [TestCase("Rocked")]
    [TestCase("BiteDown")]
    public void Constructor_PreservesEffectIdentifier(
        string id)
    {
        Assert.That(
            Create(effectId: id).EffectId,
            Is.EqualTo(id));
    }

    [Test]
    public void SeparateInstances_CanShareEffectDefinition()
    {
        var first = Create(effectInstanceId: 1);
        var second = Create(effectInstanceId: 2);

        Assert.That(
            first.EffectId,
            Is.EqualTo(second.EffectId));

        Assert.That(
            first.EffectInstanceId,
            Is.Not.EqualTo(second.EffectInstanceId));
    }

    [Test]
    public void SeparatePayloads_CanDescribeSameEffect()
    {
        var first = Create();
        var second = Create();

        Assert.That(first, Is.Not.SameAs(second));

        Assert.That(
            first.EffectInstanceId,
            Is.EqualTo(second.EffectInstanceId));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type = typeof(EffectGameplayEventPayload);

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
            Is.TypeOf<EffectGameplayEventPayload>());
    }
}