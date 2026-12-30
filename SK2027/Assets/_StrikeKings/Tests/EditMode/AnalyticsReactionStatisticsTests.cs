using System;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsReactionStatisticsTests
{
    private static AnalyticsReactionStatistics Create(
        int playerIndex = 0,
        int offered = 10,
        int claimed = 5,
        int declined = 2,
        int timedOut = 2,
        int canceled = 1,
        int submitted = 5,
        int resolved = 4)
    {
        return new AnalyticsReactionStatistics(
            playerIndex,
            offered,
            claimed,
            declined,
            timedOut,
            canceled,
            submitted,
            resolved);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_AcceptsValidPlayerIndex(int index)
    {
        Assert.That(
            Create(playerIndex: index).PlayerIndex,
            Is.EqualTo(index));
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsInvalidPlayerIndex(int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(playerIndex: index));
    }

    [Test]
    public void Constructor_PreservesAllStatistics()
    {
        var stats = Create();

        Assert.That(stats.PlayerIndex, Is.EqualTo(0));

        Assert.That(stats.WindowsOffered, Is.EqualTo(10));
        Assert.That(stats.WindowsClaimed, Is.EqualTo(5));
        Assert.That(stats.WindowsDeclined, Is.EqualTo(2));
        Assert.That(stats.WindowsTimedOut, Is.EqualTo(2));
        Assert.That(stats.WindowsCanceled, Is.EqualTo(1));

        Assert.That(stats.ReactionsSubmitted, Is.EqualTo(5));
        Assert.That(stats.ReactionsResolved, Is.EqualTo(4));
    }

    [TestCase("windowsOffered")]
    [TestCase("windowsClaimed")]
    [TestCase("windowsDeclined")]
    [TestCase("windowsTimedOut")]
    [TestCase("windowsCanceled")]
    [TestCase("reactionsSubmitted")]
    [TestCase("reactionsResolved")]
    public void Constructor_RejectsNegativeStatistic(
        string parameter)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(
                    offered:
                        parameter == "windowsOffered" ? -1 : 10,

                    claimed:
                        parameter == "windowsClaimed" ? -1 : 5,

                    declined:
                        parameter == "windowsDeclined" ? -1 : 2,

                    timedOut:
                        parameter == "windowsTimedOut" ? -1 : 2,

                    canceled:
                        parameter == "windowsCanceled" ? -1 : 1,

                    submitted:
                        parameter == "reactionsSubmitted" ? -1 : 5,

                    resolved:
                        parameter == "reactionsResolved" ? -1 : 4));

        Assert.That(
            exception.ParamName,
            Is.EqualTo(parameter));
    }

    [TestCase(9)]
    [TestCase(11)]
    [TestCase(0)]
    public void Constructor_RejectsInconsistentWindowCounts(
        int offered)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(offered: offered));
    }

    [Test]
    public void Constructor_RejectsOverflowingWindowTotals()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(
                offered: int.MaxValue,
                claimed: int.MaxValue,
                declined: 1,
                timedOut: 0,
                canceled: 0));
    }

    [TestCase(0, 1)]
    [TestCase(5, 6)]
    [TestCase(10, 11)]
    public void Constructor_RejectsExcessResolvedReactions(
        int submitted,
        int resolved)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(
                submitted: submitted,
                resolved: resolved));
    }

    [TestCase(0, 0, 0d)]
    [TestCase(10, 0, 0d)]
    [TestCase(10, 5, 0.5d)]
    [TestCase(10, 10, 1d)]
    public void ClaimRate_ReturnsExpectedRatio(
        int offered,
        int claimed,
        double expected)
    {
        var stats = Create(
            offered: offered,
            claimed: claimed,
            declined: offered - claimed,
            timedOut: 0,
            canceled: 0,
            submitted: 0,
            resolved: 0);

        Assert.That(
            stats.ClaimRate,
            Is.EqualTo(expected).Within(0.000000001d));
    }

    [TestCase(0, 0, 0d)]
    [TestCase(10, 0, 0d)]
    [TestCase(10, 2, 0.2d)]
    [TestCase(10, 10, 1d)]
    public void TimeoutRate_ReturnsExpectedRatio(
        int offered,
        int timedOut,
        double expected)
    {
        var stats = Create(
            offered: offered,
            claimed: 0,
            declined: offered - timedOut,
            timedOut: timedOut,
            canceled: 0,
            submitted: 0,
            resolved: 0);

        Assert.That(
            stats.TimeoutRate,
            Is.EqualTo(expected).Within(0.000000001d));
    }

    [TestCase(0, 0, 0d)]
    [TestCase(5, 0, 0d)]
    [TestCase(5, 4, 0.8d)]
    [TestCase(5, 5, 1d)]
    public void ReactionResolutionRate_ReturnsExpectedRatio(
        int submitted,
        int resolved,
        double expected)
    {
        var stats = Create(
            submitted: submitted,
            resolved: resolved);

        Assert.That(
            stats.ReactionResolutionRate,
            Is.EqualTo(expected).Within(0.000000001d));
    }

    [Test]
    public void Constructor_AcceptsAllZeroStatistics()
    {
        var stats = new AnalyticsReactionStatistics(
            0, 0, 0, 0, 0, 0, 0, 0);

        Assert.That(stats.ClaimRate, Is.Zero);
        Assert.That(stats.TimeoutRate, Is.Zero);
        Assert.That(stats.ReactionResolutionRate, Is.Zero);
    }

    [Test]
    public void Constructor_AllowsMultipleReactionsPerClaim()
    {
        var stats = Create(
            offered: 1,
            claimed: 1,
            declined: 0,
            timedOut: 0,
            canceled: 0,
            submitted: 2,
            resolved: 2);

        Assert.That(stats.WindowsClaimed, Is.EqualTo(1));
        Assert.That(stats.ReactionsSubmitted, Is.EqualTo(2));
        Assert.That(stats.ReactionsResolved, Is.EqualTo(2));
    }

    [Test]
    public void Constructor_AllowsClaimWithoutSubmission()
    {
        var stats = Create(
            submitted: 0,
            resolved: 0);

        Assert.That(stats.WindowsClaimed, Is.EqualTo(5));
        Assert.That(stats.ReactionsSubmitted, Is.Zero);
    }

    [Test]
    public void Constructor_AcceptsCanceledWindows()
    {
        var stats = Create(
            offered: 10,
            claimed: 0,
            declined: 0,
            timedOut: 0,
            canceled: 10,
            submitted: 0,
            resolved: 0);

        Assert.That(stats.WindowsCanceled, Is.EqualTo(10));
        Assert.That(stats.ClaimRate, Is.Zero);
        Assert.That(stats.TimeoutRate, Is.Zero);
    }

    [Test]
    public void Constructor_AcceptsMaximumConsistentCounts()
    {
        var stats = Create(
            offered: int.MaxValue,
            claimed: int.MaxValue,
            declined: 0,
            timedOut: 0,
            canceled: 0,
            submitted: int.MaxValue,
            resolved: int.MaxValue);

        Assert.That(stats.ClaimRate, Is.EqualTo(1d));
        Assert.That(
            stats.ReactionResolutionRate,
            Is.EqualTo(1d));
    }
}