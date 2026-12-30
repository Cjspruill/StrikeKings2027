using System;
using NUnit.Framework;
using StrikeKings.Core;

public class FighterAbilityGameplayEventPayloadTests
{
    private static FighterAbilityGameplayEventPayload Create(
        string fighterId = "FighterA",
        string abilityId = "AbilityA",
        string sourceCardId = null,
        long? sourceCardInstanceId = null)
    {
        return new FighterAbilityGameplayEventPayload(
            fighterId,
            abilityId,
            sourceCardId,
            sourceCardInstanceId);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create(
            "FighterA",
            "AbilityA",
            "CardA",
            42);

        Assert.That(
            payload.FighterId,
            Is.EqualTo("FighterA"));

        Assert.That(
            payload.AbilityId,
            Is.EqualTo("AbilityA"));

        Assert.That(
            payload.SourceCardId,
            Is.EqualTo("CardA"));

        Assert.That(
            payload.SourceCardInstanceId,
            Is.EqualTo(42L));

        Assert.That(payload.HasSourceCard, Is.True);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    public void Constructor_RejectsInvalidFighterId(
        string id)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(fighterId: id));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    public void Constructor_RejectsInvalidAbilityId(
        string id)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(abilityId: id));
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
    public void Constructor_RejectsCardWithoutInstance()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(sourceCardId: "CardA"));
    }

    [Test]
    public void Constructor_RejectsInstanceWithoutCard()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(sourceCardInstanceId: 1));
    }

    [Test]
    public void Constructor_AllowsCardlessAbility()
    {
        var payload = Create();

        Assert.That(payload.SourceCardId, Is.Null);
        Assert.That(payload.SourceCardInstanceId, Is.Null);
        Assert.That(payload.HasSourceCard, Is.False);
    }

    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue)]
    public void Constructor_AcceptsPositiveSourceInstanceId(
        long id)
    {
        var payload = Create(
            sourceCardId: "CardA",
            sourceCardInstanceId: id);

        Assert.That(
            payload.SourceCardInstanceId,
            Is.EqualTo(id));
    }

    [Test]
    public void SameFighter_CanHaveDifferentAbilityIds()
    {
        var first = Create(abilityId: "AbilityA");
        var second = Create(abilityId: "AbilityB");

        Assert.That(
            first.FighterId,
            Is.EqualTo(second.FighterId));

        Assert.That(
            first.AbilityId,
            Is.Not.EqualTo(second.AbilityId));
    }

    [Test]
    public void DifferentFighters_CanShareAbilityId()
    {
        var first = Create(fighterId: "FighterA");
        var second = Create(fighterId: "FighterB");

        Assert.That(
            first.FighterId,
            Is.Not.EqualTo(second.FighterId));

        Assert.That(
            first.AbilityId,
            Is.EqualTo(second.AbilityId));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type =
            typeof(FighterAbilityGameplayEventPayload);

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
            Is.TypeOf<FighterAbilityGameplayEventPayload>());
    }
}