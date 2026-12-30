using System;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsParticipantRecordTests
{
    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_AcceptsValidPlayerIndex(int index)
    {
        var record = new AnalyticsParticipantRecord(
            index, "Titan", "Human", null, 50);

        Assert.That(record.PlayerIndex, Is.EqualTo(index));
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsInvalidPlayerIndex(int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AnalyticsParticipantRecord(
                index, "Titan", "Human", null, 50));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_RejectsInvalidFighterId(string id)
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsParticipantRecord(
                0, id, "Human", null, 50));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Unknown")]
    [TestCase("human")]
    public void Constructor_RejectsInvalidController(string type)
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsParticipantRecord(
                0, "Titan", type, null, 50));
    }

    [TestCase("Easy")]
    [TestCase("Medium")]
    [TestCase("Hard")]
    public void Constructor_PreservesAIDifficulty(string difficulty)
    {
        var record = new AnalyticsParticipantRecord(
            1, "Bones", "AI", difficulty, 50);

        Assert.That(record.AIDifficulty,
            Is.EqualTo(difficulty));

        Assert.That(record.ControllerType, Is.EqualTo("AI"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_AIRequiresDifficulty(string difficulty)
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsParticipantRecord(
                1, "Bones", "AI", difficulty, 50));
    }

    [TestCase("Easy")]
    [TestCase("Medium")]
    [TestCase("Hard")]
    public void Constructor_HumanRejectsDifficulty(string difficulty)
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsParticipantRecord(
                0, "Titan", "Human", difficulty, 50));
    }

    [TestCase(null)]
    [TestCase("")]
    public void Constructor_HumanNormalizesDifficulty(string difficulty)
    {
        var record = new AnalyticsParticipantRecord(
            0, "Titan", "Human", difficulty, 50);

        Assert.That(record.AIDifficulty, Is.Empty);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsInvalidDurability(int durability)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AnalyticsParticipantRecord(
                0, "Titan", "Human", null, durability));
    }

    [Test]
    public void Constructor_PreservesParticipantData()
    {
        var record = new AnalyticsParticipantRecord(
            0, "Abraxis", "Human", null, 55);

        Assert.That(record.FighterId, Is.EqualTo("Abraxis"));
        Assert.That(record.ControllerType, Is.EqualTo("Human"));
        Assert.That(record.StartingDurability, Is.EqualTo(55));
    }
}