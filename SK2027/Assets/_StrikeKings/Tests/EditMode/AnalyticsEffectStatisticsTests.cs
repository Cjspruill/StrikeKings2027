using System;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsEffectStatisticsTests
{
    private static AnalyticsEffectStatistics Create(
        int playerIndex = 0,
        string effectId = "TestEffect",
        int applied = 3,
        int refreshed = 2,
        int triggered = 5,
        int consumed = 1,
        int expired = 1,
        int removed = 1)
    {
        return new AnalyticsEffectStatistics(
            playerIndex,
            effectId,
            applied,
            refreshed,
            triggered,
            consumed,
            expired,
            removed);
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

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_RejectsInvalidEffectId(string id)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(effectId: id));
    }

    [TestCase("Staggered")]
    [TestCase("Rocked")]
    [TestCase("BiteDown")]
    public void Constructor_PreservesEffectId(string id)
    {
        Assert.That(
            Create(effectId: id).EffectId,
            Is.EqualTo(id));
    }

    [Test]
    public void Constructor_PreservesAllStatistics()
    {
        var stats = Create();

        Assert.That(stats.PlayerIndex, Is.EqualTo(0));
        Assert.That(stats.EffectId, Is.EqualTo("TestEffect"));

        Assert.That(stats.TimesApplied, Is.EqualTo(3));
        Assert.That(stats.TimesRefreshed, Is.EqualTo(2));
        Assert.That(stats.TimesTriggered, Is.EqualTo(5));
        Assert.That(stats.TimesConsumed, Is.EqualTo(1));
        Assert.That(stats.TimesExpired, Is.EqualTo(1));
        Assert.That(stats.TimesRemoved, Is.EqualTo(1));
    }

    [TestCase("timesApplied")]
    [TestCase("timesRefreshed")]
    [TestCase("timesTriggered")]
    [TestCase("timesConsumed")]
    [TestCase("timesExpired")]
    [TestCase("timesRemoved")]
    public void Constructor_RejectsNegativeStatistic(
        string parameter)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(
                    applied:
                        parameter == "timesApplied" ? -1 : 3,

                    refreshed:
                        parameter == "timesRefreshed" ? -1 : 2,

                    triggered:
                        parameter == "timesTriggered" ? -1 : 5,

                    consumed:
                        parameter == "timesConsumed" ? -1 : 1,

                    expired:
                        parameter == "timesExpired" ? -1 : 1,

                    removed:
                        parameter == "timesRemoved" ? -1 : 1));

        Assert.That(
            exception.ParamName,
            Is.EqualTo(parameter));
    }

    [Test]
    public void Constructor_AcceptsAllZeroStatistics()
    {
        var stats = new AnalyticsEffectStatistics(
            0, "UnusedEffect",
            0, 0, 0, 0, 0, 0);

        Assert.That(stats.TimesApplied, Is.Zero);
        Assert.That(stats.TimesRefreshed, Is.Zero);
        Assert.That(stats.TimesTriggered, Is.Zero);
        Assert.That(stats.TimesConsumed, Is.Zero);
        Assert.That(stats.TimesExpired, Is.Zero);
        Assert.That(stats.TimesRemoved, Is.Zero);
    }

    [Test]
    public void Constructor_AllowsMultipleTriggersPerApplication()
    {
        var stats = Create(
            applied: 1,
            triggered: 10);

        Assert.That(stats.TimesApplied, Is.EqualTo(1));
        Assert.That(stats.TimesTriggered, Is.EqualTo(10));
    }

    [Test]
    public void Constructor_AllowsMultipleRefreshes()
    {
        var stats = Create(
            applied: 1,
            refreshed: 10);

        Assert.That(stats.TimesApplied, Is.EqualTo(1));
        Assert.That(stats.TimesRefreshed, Is.EqualTo(10));
    }

    [Test]
    public void Constructor_AcceptsMaximumCounterValues()
    {
        var stats = Create(
            applied: int.MaxValue,
            refreshed: int.MaxValue,
            triggered: int.MaxValue,
            consumed: int.MaxValue,
            expired: int.MaxValue,
            removed: int.MaxValue);

        Assert.That(
            stats.TimesTriggered,
            Is.EqualTo(int.MaxValue));
    }

    [Test]
    public void SeparatePlayers_CanTrackIdenticalEffects()
    {
        var first = Create(playerIndex: 0);
        var second = Create(playerIndex: 1);

        Assert.That(
            first.EffectId,
            Is.EqualTo(second.EffectId));

        Assert.That(
            first.PlayerIndex,
            Is.Not.EqualTo(second.PlayerIndex));
    }
}