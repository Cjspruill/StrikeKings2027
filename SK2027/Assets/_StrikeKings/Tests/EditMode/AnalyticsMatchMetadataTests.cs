using System;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsMatchMetadataTests
{
    private static AnalyticsParticipantRecord Human(int index)
    {
        return new AnalyticsParticipantRecord(
            index, "Titan", "Human", null, 50);
    }

    private static AnalyticsParticipantRecord AI(int index)
    {
        return new AnalyticsParticipantRecord(
            index, "Bones", "AI", "Hard", 50);
    }

    private static AnalyticsMatchMetadata Create(
        AnalyticsParticipantRecord first,
        AnalyticsParticipantRecord second,
        bool automated = false,
        string gameVersion = "1.0.0",
        string rulesVersion = "1.1")
    {
        return new AnalyticsMatchMetadata(
            gameVersion,
            rulesVersion,
            DateTimeOffset.UtcNow,
            automated,
            first,
            second);
    }

    [Test]
    public void Constructor_PreservesMetadata()
    {
        var first = Human(0);
        var second = AI(1);

        var metadata = Create(first, second);

        Assert.That(metadata.GameVersion, Is.EqualTo("1.0.0"));
        Assert.That(metadata.RulesVersion, Is.EqualTo("1.1"));
        Assert.That(metadata.PlayerOne, Is.SameAs(first));
        Assert.That(metadata.PlayerTwo, Is.SameAs(second));
        Assert.That(metadata.IsAutomatedPlaytest, Is.False);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_RejectsInvalidGameVersion(string version)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(Human(0), AI(1), gameVersion: version));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_RejectsInvalidRulesVersion(string version)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(Human(0), AI(1), rulesVersion: version));
    }

    [Test]
    public void Constructor_RejectsMissingPlayerOne()
    {
        Assert.Throws<ArgumentNullException>(() =>
            Create(null, AI(1)));
    }

    [Test]
    public void Constructor_RejectsMissingPlayerTwo()
    {
        Assert.Throws<ArgumentNullException>(() =>
            Create(Human(0), null));
    }

    [Test]
    public void Constructor_RejectsIncorrectPlayerOneIndex()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(Human(1), AI(1)));
    }

    [Test]
    public void Constructor_RejectsIncorrectPlayerTwoIndex()
    {
        Assert.Throws<ArgumentException>(() =>
            Create(Human(0), AI(0)));
    }

    [Test]
    public void Constructor_AcceptsHumanVersusHuman()
    {
        var metadata = Create(Human(0), Human(1));

        Assert.That(metadata.IsAutomatedPlaytest, Is.False);
    }

    [Test]
    public void Constructor_AcceptsHumanVersusAI()
    {
        var metadata = Create(Human(0), AI(1));

        Assert.That(metadata.IsAutomatedPlaytest, Is.False);
    }

    [Test]
    public void Constructor_AcceptsAutomatedAIVersusAI()
    {
        var metadata = Create(AI(0), AI(1), true);

        Assert.That(metadata.IsAutomatedPlaytest, Is.True);
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void Constructor_AutomatedPlaytestRejectsHumans(
        bool firstHuman,
        bool secondHuman)
    {
        var first = firstHuman ? Human(0) : AI(0);
        var second = secondHuman ? Human(1) : AI(1);

        Assert.Throws<ArgumentException>(() =>
            Create(first, second, true));
    }

    [Test]
    public void Constructor_NormalizesTimestampToUtc()
    {
        var timestamp = new DateTimeOffset(
            2026, 12, 29, 10, 30, 0,
            TimeSpan.FromHours(-6));

        var metadata = new AnalyticsMatchMetadata(
            "1.0.0",
            "1.1",
            timestamp,
            false,
            Human(0),
            AI(1));

        Assert.That(metadata.StartedAtUtc.Offset,
            Is.EqualTo(TimeSpan.Zero));

        Assert.That(metadata.StartedAtUtc,
            Is.EqualTo(timestamp.ToUniversalTime()));
    }

    [Test]
    public void Constructor_AllowsIdenticalFighters()
    {
        var metadata = Create(AI(0), AI(1), true);

        Assert.That(metadata.PlayerOne.FighterId,
            Is.EqualTo(metadata.PlayerTwo.FighterId));
    }

    [Test]
    public void Constructor_AllowsNonAutomatedAIVersusAI()
    {
        var metadata = Create(AI(0), AI(1));

        Assert.That(metadata.IsAutomatedPlaytest, Is.False);
    }
}