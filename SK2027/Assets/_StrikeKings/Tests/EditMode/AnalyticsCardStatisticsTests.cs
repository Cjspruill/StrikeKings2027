using System;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsCardStatisticsTests
{
    private static AnalyticsCardStatistics Create(
        int playerIndex = 0,
        string cardId = "TestCard",
        int timesDrawn = 10,
        int timesPlayed = 8,
        int timesDiscarded = 10,
        int timesResolved = 8,
        int attacksAttempted = 8,
        int attacksLanded = 6,
        int attacksMissed = 2,
        int damageDealt = 30,
        int energySpent = 12)
    {
        return new AnalyticsCardStatistics(
            playerIndex,
            cardId,
            timesDrawn,
            timesPlayed,
            timesDiscarded,
            timesResolved,
            attacksAttempted,
            attacksLanded,
            attacksMissed,
            damageDealt,
            energySpent);
    }

    // Identity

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
    public void Constructor_RejectsInvalidCardId(string id)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(cardId: id));
    }

    [TestCase("Card001")]
    [TestCase("Attack_01")]
    [TestCase("Special_01")]
    public void Constructor_PreservesCardId(string id)
    {
        Assert.That(
            Create(cardId: id).CardId,
            Is.EqualTo(id));
    }

    // Data preservation

    [Test]
    public void Constructor_PreservesAllStatistics()
    {
        var stats = Create();

        Assert.That(stats.PlayerIndex, Is.EqualTo(0));
        Assert.That(stats.CardId, Is.EqualTo("TestCard"));

        Assert.That(stats.TimesDrawn, Is.EqualTo(10));
        Assert.That(stats.TimesPlayed, Is.EqualTo(8));
        Assert.That(stats.TimesDiscarded, Is.EqualTo(10));
        Assert.That(stats.TimesResolved, Is.EqualTo(8));

        Assert.That(stats.AttacksAttempted, Is.EqualTo(8));
        Assert.That(stats.AttacksLanded, Is.EqualTo(6));
        Assert.That(stats.AttacksMissed, Is.EqualTo(2));

        Assert.That(stats.DamageDealt, Is.EqualTo(30));
        Assert.That(stats.EnergySpent, Is.EqualTo(12));
    }

    // Validation

    [TestCase("timesDrawn")]
    [TestCase("timesPlayed")]
    [TestCase("timesDiscarded")]
    [TestCase("timesResolved")]
    [TestCase("attacksAttempted")]
    [TestCase("attacksLanded")]
    [TestCase("attacksMissed")]
    [TestCase("damageDealt")]
    [TestCase("energySpent")]
    public void Constructor_RejectsNegativeStatistic(
        string parameter)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(
                    timesDrawn:
                        parameter == "timesDrawn" ? -1 : 10,

                    timesPlayed:
                        parameter == "timesPlayed" ? -1 : 8,

                    timesDiscarded:
                        parameter == "timesDiscarded" ? -1 : 10,

                    timesResolved:
                        parameter == "timesResolved" ? -1 : 8,

                    attacksAttempted:
                        parameter == "attacksAttempted" ? -1 : 8,

                    attacksLanded:
                        parameter == "attacksLanded" ? -1 : 6,

                    attacksMissed:
                        parameter == "attacksMissed" ? -1 : 2,

                    damageDealt:
                        parameter == "damageDealt" ? -1 : 30,

                    energySpent:
                        parameter == "energySpent" ? -1 : 12));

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

    // Hit rate

    [TestCase(0, 0, 0, 0d)]
    [TestCase(10, 0, 10, 0d)]
    [TestCase(10, 5, 5, 0.5d)]
    [TestCase(8, 6, 2, 0.75d)]
    [TestCase(10, 10, 0, 1d)]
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

    // Derived metrics

    [TestCase(0, 0, 0d)]
    [TestCase(5, 0, 0d)]
    [TestCase(5, 20, 4d)]
    [TestCase(8, 30, 3.75d)]
    public void AverageDamagePerAttempt_ReturnsExpectedValue(
        int attempted,
        int damage,
        double expected)
    {
        var stats = Create(
            attacksAttempted: attempted,
            attacksLanded: attempted,
            attacksMissed: 0,
            damageDealt: damage);

        Assert.That(
            stats.AverageDamagePerAttempt,
            Is.EqualTo(expected).Within(0.000000001d));
    }

    [TestCase(0, 0, 0d)]
    [TestCase(5, 0, 0d)]
    [TestCase(5, 20, 4d)]
    [TestCase(6, 30, 5d)]
    public void AverageDamagePerHit_ReturnsExpectedValue(
        int landed,
        int damage,
        double expected)
    {
        var stats = Create(
            attacksAttempted: landed,
            attacksLanded: landed,
            attacksMissed: 0,
            damageDealt: damage);

        Assert.That(
            stats.AverageDamagePerHit,
            Is.EqualTo(expected).Within(0.000000001d));
    }

    [TestCase(0, 0, 0d)]
    [TestCase(0, 20, 0d)]
    [TestCase(10, 0, 0d)]
    [TestCase(10, 20, 2d)]
    [TestCase(12, 30, 2.5d)]
    public void DamagePerEnergy_ReturnsExpectedValue(
        int energy,
        int damage,
        double expected)
    {
        var stats = Create(
            energySpent: energy,
            damageDealt: damage);

        Assert.That(
            stats.DamagePerEnergy,
            Is.EqualTo(expected).Within(0.000000001d));
    }

    // Special cases

    [Test]
    public void Constructor_AcceptsAllZeroStatistics()
    {
        var stats = new AnalyticsCardStatistics(
            0,
            "UnusedCard",
            0, 0, 0, 0, 0,
            0, 0, 0, 0);

        Assert.That(stats.AttackHitRate, Is.Zero);
        Assert.That(stats.AverageDamagePerAttempt, Is.Zero);
        Assert.That(stats.AverageDamagePerHit, Is.Zero);
        Assert.That(stats.DamagePerEnergy, Is.Zero);
    }

    [Test]
    public void Constructor_AcceptsNonAttackCard()
    {
        var stats = Create(
            cardId: "SpecialCard",
            timesPlayed: 3,
            timesResolved: 3,
            attacksAttempted: 0,
            attacksLanded: 0,
            attacksMissed: 0,
            damageDealt: 0,
            energySpent: 0);

        Assert.That(stats.TimesResolved, Is.EqualTo(3));
        Assert.That(stats.AttackHitRate, Is.Zero);
    }

    [Test]
    public void Constructor_AcceptsMaximumConsistentCounts()
    {
        var stats = Create(
            attacksAttempted: int.MaxValue,
            attacksLanded: int.MaxValue,
            attacksMissed: 0);

        Assert.That(stats.AttackHitRate, Is.EqualTo(1d));
    }

    [Test]
    public void Constructor_AllowsIndependentLifecycleCounts()
    {
        var stats = Create(
            timesDrawn: 2,
            timesPlayed: 5,
            timesDiscarded: 7,
            timesResolved: 4);

        Assert.That(stats.TimesDrawn, Is.EqualTo(2));
        Assert.That(stats.TimesPlayed, Is.EqualTo(5));
        Assert.That(stats.TimesDiscarded, Is.EqualTo(7));
        Assert.That(stats.TimesResolved, Is.EqualTo(4));
    }

    [Test]
    public void SeparatePlayers_CanTrackIdenticalCardIds()
    {
        var first = Create(playerIndex: 0);
        var second = Create(playerIndex: 1);

        Assert.That(first.CardId, Is.EqualTo(second.CardId));

        Assert.That(
            first.PlayerIndex,
            Is.Not.EqualTo(second.PlayerIndex));
    }

    [Test]
    public void Constructor_AllowsDamageWithoutAttackAttempt()
    {
        var stats = Create(
            attacksAttempted: 0,
            attacksLanded: 0,
            attacksMissed: 0,
            damageDealt: 10);

        Assert.That(stats.DamageDealt, Is.EqualTo(10));
        Assert.That(stats.AttackHitRate, Is.Zero);
    }
}