using System;
using NUnit.Framework;
using StrikeKings.Core;

public class AttackGameplayEventPayloadTests
{
    private static AttackGameplayEventPayload Create(
        long sequenceId = 1,
        int attackIndex = 0,
        string cardId = "TestCard",
        long instanceId = 1,
        int accuracy = 3,
        int? diceRoll = 4,
        int energySpent = 2)
    {
        return new AttackGameplayEventPayload(
            sequenceId,
            attackIndex,
            cardId,
            instanceId,
            accuracy,
            diceRoll,
            energySpent);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create(
            sequenceId: 10,
            attackIndex: 2,
            cardId: "TestAttack",
            instanceId: 20,
            accuracy: 3,
            diceRoll: 5,
            energySpent: 2);

        Assert.That(payload.AttackSequenceId, Is.EqualTo(10L));
        Assert.That(payload.AttackIndex, Is.EqualTo(2));
        Assert.That(payload.CardId, Is.EqualTo("TestAttack"));
        Assert.That(payload.CardInstanceId, Is.EqualTo(20L));
        Assert.That(payload.EffectiveAccuracy, Is.EqualTo(3));
        Assert.That(payload.DiceRoll, Is.EqualTo(5));
        Assert.That(payload.EnergySpent, Is.EqualTo(2));
        Assert.That(payload.HasDiceRoll, Is.True);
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

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(int.MaxValue)]
    public void Constructor_AcceptsNonNegativeAttackIndex(
        int index)
    {
        Assert.That(
            Create(attackIndex: index).AttackIndex,
            Is.EqualTo(index));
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

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    public void Constructor_AcceptsValidAccuracy(int accuracy)
    {
        Assert.That(
            Create(accuracy: accuracy).EffectiveAccuracy,
            Is.EqualTo(accuracy));
    }

    [TestCase(-1)]
    [TestCase(6)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsInvalidAccuracy(int accuracy)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(accuracy: accuracy));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(6)]
    public void Constructor_AcceptsValidDiceRoll(int roll)
    {
        var payload = Create(diceRoll: roll);

        Assert.That(payload.DiceRoll, Is.EqualTo(roll));
        Assert.That(payload.HasDiceRoll, Is.True);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(7)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsInvalidDiceRoll(int roll)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(diceRoll: roll));
    }

    [TestCase(0)]
    [TestCase(3)]
    [TestCase(5)]
    public void Constructor_AllowsMissingDiceRoll(int accuracy)
    {
        var payload = Create(
            accuracy: accuracy,
            diceRoll: null);

        Assert.That(payload.DiceRoll, Is.Null);
        Assert.That(payload.HasDiceRoll, Is.False);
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
    public void Constructor_RejectsNegativeEnergyCost(int cost)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(energySpent: cost));
    }

    [Test]
    public void Constructor_AllowsAutomaticHitWithoutRoll()
    {
        var payload = Create(
            accuracy: 0,
            diceRoll: null);

        Assert.That(payload.EffectiveAccuracy, Is.Zero);
        Assert.That(payload.HasDiceRoll, Is.False);
    }

    [Test]
    public void Constructor_DoesNotDetermineAttackOutcome()
    {
        var payload = Create(
            accuracy: 5,
            diceRoll: 1);

        Assert.That(payload.EffectiveAccuracy, Is.EqualTo(5));
        Assert.That(payload.DiceRoll, Is.EqualTo(1));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type = typeof(AttackGameplayEventPayload);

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
            Is.TypeOf<AttackGameplayEventPayload>());
    }
}