using System;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsMatchOutcomeTests
{
    private static AnalyticsMatchOutcome Create(
        int winner = 0,
        string reason = "DurabilityDepleted",
        int turns = 10,
        int rounds = 5)
    {
        return new AnalyticsMatchOutcome(
            winner,
            reason,
            turns,
            rounds,
            DateTimeOffset.UtcNow);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_AcceptsValidWinner(int winner)
    {
        Assert.That(
            Create(winner: winner).WinnerPlayerIndex,
            Is.EqualTo(winner));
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
            Create(reason: reason));
    }

    [TestCase("DurabilityDepleted")]
    [TestCase("DeckExhaustion")]
    public void Constructor_PreservesVictoryReason(
        string reason)
    {
        Assert.That(
            Create(reason: reason).VictoryReason,
            Is.EqualTo(reason));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeTurns(int turns)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(turns: turns));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeRounds(int rounds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(rounds: rounds));
    }

    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(10, 5)]
    [TestCase(11, 6)]
    public void Constructor_PreservesMatchLength(
        int turns,
        int rounds)
    {
        var outcome = Create(
            turns: turns,
            rounds: rounds);

        Assert.That(outcome.TotalTurns, Is.EqualTo(turns));
        Assert.That(outcome.TotalRounds, Is.EqualTo(rounds));
    }

    [Test]
    public void Constructor_NormalizesTimestampToUtc()
    {
        var timestamp = new DateTimeOffset(
            2026, 12, 29, 10, 30, 0,
            TimeSpan.FromHours(-6));

        var outcome = new AnalyticsMatchOutcome(
            0,
            "DurabilityDepleted",
            10,
            5,
            timestamp);

        Assert.That(
            outcome.CompletedAtUtc.Offset,
            Is.EqualTo(TimeSpan.Zero));

        Assert.That(
            outcome.CompletedAtUtc,
            Is.EqualTo(timestamp.ToUniversalTime()));
    }
}