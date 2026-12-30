using System;
using NUnit.Framework;
using StrikeKings.Core;

public class DamageGameplayEventPayloadTests
{
    private static DamageGameplayEventPayload Create(
        long sequenceId = 1,
        int attackIndex = 0,
        string cardId = "TestCard",
        long instanceId = 1,
        int resolvedDamage = 10,
        int actualDurabilityLost = 8)
    {
        return new DamageGameplayEventPayload(
            sequenceId,
            attackIndex,
            cardId,
            instanceId,
            resolvedDamage,
            actualDurabilityLost);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create();

        Assert.That(payload.AttackSequenceId, Is.EqualTo(1L));
        Assert.That(payload.AttackIndex, Is.Zero);
        Assert.That(payload.CardId, Is.EqualTo("TestCard"));
        Assert.That(payload.CardInstanceId, Is.EqualTo(1L));
        Assert.That(payload.ResolvedDamage, Is.EqualTo(10));
        Assert.That(payload.ActualDurabilityLost, Is.EqualTo(8));
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidSequenceId(long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(sequenceId: id));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeAttackIndex(
        int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(attackIndex: index));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_RejectsInvalidCardId(string id)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(cardId: id));
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidInstanceId(long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(instanceId: id));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeResolvedDamage(
        int damage)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(resolvedDamage: damage));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeDurabilityLoss(
        int damage)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(actualDurabilityLost: damage));
    }

    [TestCase(0, 0)]
    [TestCase(10, 10)]
    [TestCase(10, 5)]
    [TestCase(10, 0)]
    [TestCase(5, 10)]
    [TestCase(int.MaxValue, int.MaxValue)]
    public void Constructor_PreservesIndependentDamageValues(
        int resolved,
        int actual)
    {
        var payload = Create(
            resolvedDamage: resolved,
            actualDurabilityLost: actual);

        Assert.That(
            payload.ResolvedDamage,
            Is.EqualTo(resolved));

        Assert.That(
            payload.ActualDurabilityLost,
            Is.EqualTo(actual));
    }

    [Test]
    public void Constructor_SupportsZeroDamageContact()
    {
        var payload = Create(
            resolvedDamage: 0,
            actualDurabilityLost: 0);

        Assert.That(payload.ResolvedDamage, Is.Zero);
        Assert.That(payload.ActualDurabilityLost, Is.Zero);
    }

    [Test]
    public void Constructor_SupportsOverkillAccounting()
    {
        var payload = Create(
            resolvedDamage: 15,
            actualDurabilityLost: 4);

        Assert.That(payload.ResolvedDamage, Is.EqualTo(15));
        Assert.That(payload.ActualDurabilityLost, Is.EqualTo(4));
    }

    [Test]
    public void SeparatePayloads_PreserveIndependentAttacks()
    {
        var first = Create(attackIndex: 0);
        var second = Create(attackIndex: 1);

        Assert.That(
            first.AttackSequenceId,
            Is.EqualTo(second.AttackSequenceId));

        Assert.That(
            first.AttackIndex,
            Is.Not.EqualTo(second.AttackIndex));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type = typeof(DamageGameplayEventPayload);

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
            Is.TypeOf<DamageGameplayEventPayload>());
    }
}