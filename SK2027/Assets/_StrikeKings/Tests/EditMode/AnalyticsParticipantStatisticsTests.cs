using System;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsParticipantStatisticsTests
{
    private static AnalyticsParticipantStatistics Create(
        int playerIndex = 0,
        int finalDurability = 25,
        int finalEnergy = 3,
        int attacksAttempted = 10,
        int attacksLanded = 6,
        int attacksMissed = 4,
        int damageDealt = 40,
        int damageReceived = 25,
        int energyGained = 20,
        int energySpent = 17,
        int cardsDrawn = 30,
        int cardsDiscarded = 15,
        int deckRefreshes = 1)
    {
        return new AnalyticsParticipantStatistics(
            playerIndex,
            finalDurability,
            finalEnergy,
            attacksAttempted,
            attacksLanded,
            attacksMissed,
            damageDealt,
            damageReceived,
            energyGained,
            energySpent,
            cardsDrawn,
            cardsDiscarded,
            deckRefreshes);
    }

    [Test]
    public void Constructor_PreservesAllStatistics()
    {
        var stats = Create();

        Assert.That(stats.PlayerIndex, Is.EqualTo(0));
        Assert.That(stats.FinalDurability, Is.EqualTo(25));
        Assert.That(stats.FinalEnergy, Is.EqualTo(3));

        Assert.That(stats.AttacksAttempted, Is.EqualTo(10));
        Assert.That(stats.AttacksLanded, Is.EqualTo(6));
        Assert.That(stats.AttacksMissed, Is.EqualTo(4));

        Assert.That(stats.DamageDealt, Is.EqualTo(40));
        Assert.That(stats.DamageReceived, Is.EqualTo(25));

        Assert.That(stats.EnergyGained, Is.EqualTo(20));
        Assert.That(stats.EnergySpent, Is.EqualTo(17));

        Assert.That(stats.CardsDrawn, Is.EqualTo(30));
        Assert.That(stats.CardsDiscarded, Is.EqualTo(15));
        Assert.That(stats.DeckRefreshes, Is.EqualTo(1));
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
    public void Constructor_RejectsInvalidPlayerIndex(int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(playerIndex: index));
    }

    [TestCase("finalDurability")]
    [TestCase("finalEnergy")]
    [TestCase("attacksAttempted")]
    [TestCase("attacksLanded")]
    [TestCase("attacksMissed")]
    [TestCase("damageDealt")]
    [TestCase("damageReceived")]
    [TestCase("energyGained")]
    [TestCase("energySpent")]
    [TestCase("cardsDrawn")]
    [TestCase("cardsDiscarded")]
    [TestCase("deckRefreshes")]
    public void Constructor_RejectsNegativeStatistic(
        string parameter)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(
                    finalDurability:
                        parameter == "finalDurability" ? -1 : 25,

                    finalEnergy:
                        parameter == "finalEnergy" ? -1 : 3,

                    attacksAttempted:
                        parameter == "attacksAttempted" ? -1 : 10,

                    attacksLanded:
                        parameter == "attacksLanded" ? -1 : 6,

                    attacksMissed:
                        parameter == "attacksMissed" ? -1 : 4,

                    damageDealt:
                        parameter == "damageDealt" ? -1 : 40,

                    damageReceived:
                        parameter == "damageReceived" ? -1 : 25,

                    energyGained:
                        parameter == "energyGained" ? -1 : 20,

                    energySpent:
                        parameter == "energySpent" ? -1 : 17,

                    cardsDrawn:
                        parameter == "cardsDrawn" ? -1 : 30,

                    cardsDiscarded:
                        parameter == "cardsDiscarded" ? -1 : 15,

                    deckRefreshes:
                        parameter == "deckRefreshes" ? -1 : 1));

        Assert.That(
            exception.ParamName,
            Is.EqualTo(parameter));
    }

    [TestCase(10, 5, 4)]
    [TestCase(10, 6, 5)]
    [TestCase(0, 1, 0)]
    [TestCase(0, 0, 1)]
    [TestCase(int.MaxValue, int.MaxValue, 1)]
    public void Constructor_RejectsInconsistentAttackCounts(
        int attempted,
        int landed,
        int missed)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(
                attacksAttempted: attempted,
                attacksLanded: landed,
                attacksMissed: missed));
    }

    [TestCase(0, 0, 0, 0d)]
    [TestCase(10, 0, 10, 0d)]
    [TestCase(10, 5, 5, 0.5d)]
    [TestCase(10, 6, 4, 0.6d)]
    [TestCase(10, 10, 0, 1d)]
    [TestCase(3, 1, 2, 0.3333333333333333d)]
    public void AttackHitRate_ReturnsExpectedRatio(
        int attempted,
        int landed,
        int missed,
        double expected)
    {
        var stats = Create(
            attacksAttempted: attempted,
            attacksLanded: landed,
            attacksMissed: missed);

        Assert.That(
            stats.AttackHitRate,
            Is.EqualTo(expected).Within(0.000000001d));
    }

    [Test]
    public void Constructor_AcceptsAllZeroStatistics()
    {
        var stats = new AnalyticsParticipantStatistics(
            0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0);

        Assert.That(stats.FinalDurability, Is.Zero);
        Assert.That(stats.FinalEnergy, Is.Zero);
        Assert.That(stats.AttackHitRate, Is.Zero);
    }

    [Test]
    public void Constructor_AcceptsMaximumConsistentAttackCounts()
    {
        var stats = Create(
            attacksAttempted: int.MaxValue,
            attacksLanded: int.MaxValue,
            attacksMissed: 0);

        Assert.That(stats.AttackHitRate, Is.EqualTo(1d));
    }

    [Test]
    public void Constructor_AcceptsIndependentDamageTotals()
    {
        var stats = Create(
            damageDealt: 0,
            damageReceived: 50);

        Assert.That(stats.DamageDealt, Is.Zero);
        Assert.That(stats.DamageReceived, Is.EqualTo(50));
    }
}