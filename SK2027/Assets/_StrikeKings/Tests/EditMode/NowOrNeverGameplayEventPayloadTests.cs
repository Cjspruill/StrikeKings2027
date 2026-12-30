using System;
using NUnit.Framework;
using StrikeKings.Core;

public class NowOrNeverGameplayEventPayloadTests
{
    private static NowOrNeverGameplayEventPayload Create(
        long attemptId = 1,
        int energySpent = 5,
        int? firstDiceRoll = null,
        int? secondDiceRoll = null)
    {
        return new NowOrNeverGameplayEventPayload(
            attemptId,
            energySpent,
            firstDiceRoll,
            secondDiceRoll);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create(
            attemptId: 10,
            energySpent: 8,
            firstDiceRoll: 4,
            secondDiceRoll: 4);

        Assert.That(payload.AttemptId, Is.EqualTo(10L));
        Assert.That(payload.EnergySpent, Is.EqualTo(8));
        Assert.That(payload.FirstDiceRoll, Is.EqualTo(4));
        Assert.That(payload.SecondDiceRoll, Is.EqualTo(4));
        Assert.That(payload.HasDiceResults, Is.True);
        Assert.That(payload.DiceMatch, Is.True);
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidAttemptId(long id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(attemptId: id));
    }

    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue)]
    public void Constructor_AcceptsPositiveAttemptId(long id)
    {
        Assert.That(
            Create(attemptId: id).AttemptId,
            Is.EqualTo(id));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(10)]
    [TestCase(int.MaxValue)]
    public void Constructor_AcceptsNonNegativeEnergySpent(
        int energy)
    {
        Assert.That(
            Create(energySpent: energy).EnergySpent,
            Is.EqualTo(energy));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeEnergySpent(
        int energy)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(energySpent: energy));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(7)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsInvalidFirstDiceRoll(
        int roll)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(
                firstDiceRoll: roll,
                secondDiceRoll: 1));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(7)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsInvalidSecondDiceRoll(
        int roll)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(
                firstDiceRoll: 1,
                secondDiceRoll: roll));
    }

    [Test]
    public void Constructor_RejectsMissingFirstDiceRoll()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(secondDiceRoll: 1));
    }

    [Test]
    public void Constructor_RejectsMissingSecondDiceRoll()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(firstDiceRoll: 1));
    }

    [Test]
    public void Constructor_AllowsUnresolvedAttempt()
    {
        var payload = Create();

        Assert.That(payload.FirstDiceRoll, Is.Null);
        Assert.That(payload.SecondDiceRoll, Is.Null);
        Assert.That(payload.HasDiceResults, Is.False);
        Assert.That(payload.DiceMatch, Is.Null);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(6)]
    public void DiceMatch_ReturnsTrueForMatchingResults(
        int roll)
    {
        var payload = Create(
            firstDiceRoll: roll,
            secondDiceRoll: roll);

        Assert.That(payload.HasDiceResults, Is.True);
        Assert.That(payload.DiceMatch, Is.True);
    }

    [TestCase(1, 2)]
    [TestCase(2, 1)]
    [TestCase(3, 4)]
    [TestCase(5, 6)]
    [TestCase(6, 1)]
    public void DiceMatch_ReturnsFalseForDifferentResults(
        int first,
        int second)
    {
        var payload = Create(
            firstDiceRoll: first,
            secondDiceRoll: second);

        Assert.That(payload.HasDiceResults, Is.True);
        Assert.That(payload.DiceMatch, Is.False);
    }

    [Test]
    public void SeparatePayloads_CanDescribeSameAttempt()
    {
        var attempted = Create(attemptId: 10);

        var resolved = Create(
            attemptId: 10,
            firstDiceRoll: 4,
            secondDiceRoll: 4);

        Assert.That(
            attempted.AttemptId,
            Is.EqualTo(resolved.AttemptId));

        Assert.That(attempted.HasDiceResults, Is.False);
        Assert.That(resolved.HasDiceResults, Is.True);
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type =
            typeof(NowOrNeverGameplayEventPayload);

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
            Is.TypeOf<NowOrNeverGameplayEventPayload>());
    }
}