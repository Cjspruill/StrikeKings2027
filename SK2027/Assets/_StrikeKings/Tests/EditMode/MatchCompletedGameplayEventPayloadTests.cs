using System;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchCompletedGameplayEventPayloadTests
{
    private static MatchCompletedGameplayEventPayload Create(
        int winner = 0,
        string victoryReason = "DurabilityDepleted",
        int totalTurns = 10,
        int totalRounds = 5)
    {
        return new MatchCompletedGameplayEventPayload(
            winner,
            victoryReason,
            totalTurns,
            totalRounds);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create();

        Assert.That(payload.WinnerPlayerIndex, Is.Zero);
        Assert.That(payload.LoserPlayerIndex, Is.EqualTo(1));

        Assert.That(
            payload.VictoryReason,
            Is.EqualTo("DurabilityDepleted"));

        Assert.That(payload.TotalTurns, Is.EqualTo(10));
        Assert.That(payload.TotalRounds, Is.EqualTo(5));
    }

    [TestCase(0, 1)]
    [TestCase(1, 0)]
    public void LoserPlayerIndex_ReturnsOtherParticipant(
        int winner,
        int loser)
    {
        Assert.That(
            Create(winner: winner).LoserPlayerIndex,
            Is.EqualTo(loser));
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsInvalidWinner(int winner)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(winner: winner));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_RejectsInvalidVictoryReason(
        string reason)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(victoryReason: reason));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(100)]
    [TestCase(int.MaxValue)]
    public void Constructor_AcceptsNonNegativeTurnCount(
        int count)
    {
        Assert.That(
            Create(totalTurns: count).TotalTurns,
            Is.EqualTo(count));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeTurnCount(
        int count)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(totalTurns: count));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(100)]
    [TestCase(int.MaxValue)]
    public void Constructor_AcceptsNonNegativeRoundCount(
        int count)
    {
        Assert.That(
            Create(totalRounds: count).TotalRounds,
            Is.EqualTo(count));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeRoundCount(
        int count)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(totalRounds: count));
    }

    [TestCase("DurabilityDepleted")]
    [TestCase("DeckExhaustion")]
    [TestCase("NowOrNever")]
    public void Constructor_PreservesVictoryReason(
        string reason)
    {
        Assert.That(
            Create(victoryReason: reason).VictoryReason,
            Is.EqualTo(reason));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type =
            typeof(MatchCompletedGameplayEventPayload);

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
            Is.TypeOf<MatchCompletedGameplayEventPayload>());
    }
}