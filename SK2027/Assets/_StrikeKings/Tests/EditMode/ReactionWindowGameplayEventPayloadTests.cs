using System;
using NUnit.Framework;
using StrikeKings.Core;

public class ReactionWindowGameplayEventPayloadTests
{
    private static ReactionWindowGameplayEventPayload Create(
        long windowId = 1,
        string windowType = "TestWindow",
        long? attackSequenceId = null,
        int? attackIndex = null)
    {
        return new ReactionWindowGameplayEventPayload(
            windowId,
            windowType,
            attackSequenceId,
            attackIndex);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create(
            10, "TestWindow", 20, 2);

        Assert.That(
            payload.ReactionWindowId,
            Is.EqualTo(10L));

        Assert.That(
            payload.WindowType,
            Is.EqualTo("TestWindow"));

        Assert.That(
            payload.AttackSequenceId,
            Is.EqualTo(20L));

        Assert.That(payload.AttackIndex, Is.EqualTo(2));
        Assert.That(payload.HasAttackContext, Is.True);
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidWindowId(long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(windowId: id));
    }

    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue)]
    public void Constructor_AcceptsPositiveWindowId(long id)
    {
        Assert.That(
            Create(windowId: id).ReactionWindowId,
            Is.EqualTo(id));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("\t")]
    public void Constructor_RejectsInvalidWindowType(
        string type)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(windowType: type));
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidAttackSequenceId(
        long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(attackSequenceId: id));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeAttackIndex(
        int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(
                attackSequenceId: 1,
                attackIndex: index));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(int.MaxValue)]
    public void Constructor_AcceptsNonNegativeAttackIndex(
        int index)
    {
        Assert.That(
            Create(
                attackSequenceId: 1,
                attackIndex: index).AttackIndex,
            Is.EqualTo(index));
    }

    [Test]
    public void Constructor_RejectsAttackIndexWithoutSequence()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(attackIndex: 0));
    }

    [Test]
    public void Constructor_AllowsNoAttackContext()
    {
        var payload = Create();

        Assert.That(payload.AttackSequenceId, Is.Null);
        Assert.That(payload.AttackIndex, Is.Null);
        Assert.That(payload.HasAttackContext, Is.False);
    }

    [Test]
    public void Constructor_AllowsSequenceWithoutAttackIndex()
    {
        var payload = Create(attackSequenceId: 1);

        Assert.That(payload.AttackSequenceId, Is.EqualTo(1L));
        Assert.That(payload.AttackIndex, Is.Null);
        Assert.That(payload.HasAttackContext, Is.True);
    }

    [Test]
    public void SeparateWindows_CanShareAttackContext()
    {
        var first = Create(
            windowId: 1,
            attackSequenceId: 10,
            attackIndex: 0);

        var second = Create(
            windowId: 2,
            attackSequenceId: 10,
            attackIndex: 0);

        Assert.That(
            first.ReactionWindowId,
            Is.Not.EqualTo(second.ReactionWindowId));

        Assert.That(
            first.AttackSequenceId,
            Is.EqualTo(second.AttackSequenceId));

        Assert.That(
            first.AttackIndex,
            Is.EqualTo(second.AttackIndex));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type =
            typeof(ReactionWindowGameplayEventPayload);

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
            Is.TypeOf<ReactionWindowGameplayEventPayload>());
    }
}