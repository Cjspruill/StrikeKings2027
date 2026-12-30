using System;
using NUnit.Framework;
using StrikeKings.Core;

public class AttackSequenceGameplayEventPayloadTests
{
    private static AttackSequenceGameplayEventPayload Create(
        long sequenceId = 1,
        int committed = 3,
        int resolved = 1,
        int canceled = 1)
    {
        return new AttackSequenceGameplayEventPayload(
            sequenceId,
            committed,
            resolved,
            canceled);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create();

        Assert.That(payload.AttackSequenceId, Is.EqualTo(1L));
        Assert.That(payload.CommittedAttackCount, Is.EqualTo(3));
        Assert.That(payload.ResolvedAttackCount, Is.EqualTo(1));
        Assert.That(payload.CanceledAttackCount, Is.EqualTo(1));
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidSequenceId(long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(sequenceId: id));
    }

    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue)]
    public void Constructor_AcceptsValidSequenceId(long id)
    {
        Assert.That(
            Create(sequenceId: id).AttackSequenceId,
            Is.EqualTo(id));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsInvalidCommittedCount(
        int count)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(committed: count));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeResolvedCount(
        int count)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(resolved: count));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeCanceledCount(
        int count)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(canceled: count));
    }

    [TestCase(3, 4, 0)]
    [TestCase(3, 0, 4)]
    [TestCase(3, 2, 2)]
    [TestCase(int.MaxValue, int.MaxValue, 1)]
    public void Constructor_RejectsExcessAccountedAttacks(
        int committed,
        int resolved,
        int canceled)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(
                committed: committed,
                resolved: resolved,
                canceled: canceled));
    }

    [TestCase(3, 0, 0, 3)]
    [TestCase(3, 1, 0, 2)]
    [TestCase(3, 1, 1, 1)]
    [TestCase(3, 3, 0, 0)]
    [TestCase(3, 1, 2, 0)]
    [TestCase(3, 0, 3, 0)]
    public void RemainingAttackCount_ReturnsExpectedValue(
        int committed,
        int resolved,
        int canceled,
        int expected)
    {
        var payload = Create(
            committed: committed,
            resolved: resolved,
            canceled: canceled);

        Assert.That(
            payload.RemainingAttackCount,
            Is.EqualTo(expected));

        Assert.That(
            payload.IsFullyAccountedFor,
            Is.EqualTo(expected == 0));
    }

    [Test]
    public void Constructor_AcceptsMaximumConsistentCounts()
    {
        var payload = Create(
            committed: int.MaxValue,
            resolved: int.MaxValue,
            canceled: 0);

        Assert.That(payload.RemainingAttackCount, Is.Zero);
        Assert.That(payload.IsFullyAccountedFor, Is.True);
    }

    [Test]
    public void Constructor_DoesNotEnforceChainLength()
    {
        var payload = Create(
            committed: 10,
            resolved: 0,
            canceled: 0);

        Assert.That(
            payload.CommittedAttackCount,
            Is.EqualTo(10));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type =
            typeof(AttackSequenceGameplayEventPayload);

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
            Is.TypeOf<AttackSequenceGameplayEventPayload>());
    }
}