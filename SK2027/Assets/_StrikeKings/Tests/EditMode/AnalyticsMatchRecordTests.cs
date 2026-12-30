using System;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsMatchRecordTests
{
    private static readonly DateTimeOffset StartTime =
        new DateTimeOffset(
            2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    private static AnalyticsMatchMetadata CreateMetadata()
    {
        return new AnalyticsMatchMetadata(
            "1.0.0",
            "1.1",
            StartTime,
            false,
            new AnalyticsParticipantRecord(
                0, "Titan", "Human", null, 50),
            new AnalyticsParticipantRecord(
                1, "Bones", "AI", "Hard", 50));
    }

    private static AnalyticsMatchOutcome CreateOutcome(
        int winner = 0,
        int durationSeconds = 300)
    {
        return new AnalyticsMatchOutcome(
            winner,
            "DurabilityDepleted",
            10,
            5,
            StartTime.AddSeconds(durationSeconds));
    }

    private static AnalyticsParticipantStatistics CreateStats(
        int playerIndex)
    {
        return new AnalyticsParticipantStatistics(
            playerIndex,
            25,
            3,
            10,
            6,
            4,
            40,
            25,
            20,
            17,
            30,
            15,
            1);
    }

    private static AnalyticsMatchRecord Create(
        int seed = 12345,
        int winner = 0,
        int durationSeconds = 300)
    {
        return new AnalyticsMatchRecord(
            Guid.NewGuid(),
            seed,
            CreateMetadata(),
            CreateOutcome(winner, durationSeconds),
            CreateStats(0),
            CreateStats(1));
    }

    // Schema and identity

    [Test]
    public void Constructor_UsesCurrentSchemaVersion()
    {
        Assert.That(
            Create().SchemaVersion,
            Is.EqualTo(
                AnalyticsMatchRecord.CurrentSchemaVersion));
    }

    [Test]
    public void CurrentSchemaVersion_IsPositive()
    {
        Assert.That(
            AnalyticsMatchRecord.CurrentSchemaVersion,
            Is.GreaterThan(0));
    }

    [Test]
    public void Constructor_PreservesMatchId()
    {
        Guid id = Guid.NewGuid();

        var record = new AnalyticsMatchRecord(
            id,
            12345,
            CreateMetadata(),
            CreateOutcome(),
            CreateStats(0),
            CreateStats(1));

        Assert.That(record.MatchId, Is.EqualTo(id));
    }

    [Test]
    public void Constructor_RejectsEmptyMatchId()
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsMatchRecord(
                Guid.Empty,
                12345,
                CreateMetadata(),
                CreateOutcome(),
                CreateStats(0),
                CreateStats(1)));
    }

    [TestCase(0)]
    [TestCase(12345)]
    [TestCase(-12345)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Constructor_PreservesSeed(int seed)
    {
        Assert.That(Create(seed: seed).Seed, Is.EqualTo(seed));
    }

    [Test]
    public void SeparateRecords_PreserveIndependentIdentity()
    {
        var first = Create();
        var second = Create();

        Assert.That(
            first.MatchId,
            Is.Not.EqualTo(second.MatchId));
    }

    // Composition

    [Test]
    public void Constructor_PreservesAllRecords()
    {
        var metadata = CreateMetadata();
        var outcome = CreateOutcome();
        var first = CreateStats(0);
        var second = CreateStats(1);

        var record = new AnalyticsMatchRecord(
            Guid.NewGuid(),
            12345,
            metadata,
            outcome,
            first,
            second);

        Assert.That(record.Metadata, Is.SameAs(metadata));
        Assert.That(record.Outcome, Is.SameAs(outcome));

        Assert.That(
            record.PlayerOneStatistics,
            Is.SameAs(first));

        Assert.That(
            record.PlayerTwoStatistics,
            Is.SameAs(second));
    }

    [TestCase("metadata")]
    [TestCase("outcome")]
    [TestCase("playerOneStatistics")]
    [TestCase("playerTwoStatistics")]
    public void Constructor_RejectsMissingRecord(
        string parameter)
    {
        var exception =
            Assert.Throws<ArgumentNullException>(() =>
                new AnalyticsMatchRecord(
                    Guid.NewGuid(),
                    12345,

                    parameter == "metadata"
                        ? null
                        : CreateMetadata(),

                    parameter == "outcome"
                        ? null
                        : CreateOutcome(),

                    parameter == "playerOneStatistics"
                        ? null
                        : CreateStats(0),

                    parameter == "playerTwoStatistics"
                        ? null
                        : CreateStats(1)));

        Assert.That(
            exception.ParamName,
            Is.EqualTo(parameter));
    }

    // Cross-record validation

    [Test]
    public void Constructor_RejectsIncorrectPlayerOneStatistics()
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                new AnalyticsMatchRecord(
                    Guid.NewGuid(),
                    12345,
                    CreateMetadata(),
                    CreateOutcome(),
                    CreateStats(1),
                    CreateStats(1)));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("playerOneStatistics"));
    }

    [Test]
    public void Constructor_RejectsIncorrectPlayerTwoStatistics()
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                new AnalyticsMatchRecord(
                    Guid.NewGuid(),
                    12345,
                    CreateMetadata(),
                    CreateOutcome(),
                    CreateStats(0),
                    CreateStats(0)));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("playerTwoStatistics"));
    }

    [Test]
    public void Constructor_RejectsSwappedStatistics()
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsMatchRecord(
                Guid.NewGuid(),
                12345,
                CreateMetadata(),
                CreateOutcome(),
                CreateStats(1),
                CreateStats(0)));
    }

    [TestCase(-1)]
    [TestCase(-300)]
    public void Constructor_RejectsCompletionBeforeStart(
        int seconds)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(durationSeconds: seconds));
    }

    // Duration

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(300)]
    [TestCase(3600)]
    [TestCase(86400)]
    public void Duration_ReturnsElapsedTime(int seconds)
    {
        var record = Create(durationSeconds: seconds);

        Assert.That(
            record.Duration,
            Is.EqualTo(TimeSpan.FromSeconds(seconds)));
    }

    // Winner and loser

    [TestCase(0)]
    [TestCase(1)]
    public void Winner_ReturnsCorrectParticipant(int winner)
    {
        var record = Create(winner: winner);

        Assert.That(
            record.Winner.PlayerIndex,
            Is.EqualTo(winner));

        Assert.That(
            record.Winner,
            Is.SameAs(record.GetParticipant(winner)));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Loser_ReturnsCorrectParticipant(int winner)
    {
        var record = Create(winner: winner);

        Assert.That(
            record.Loser.PlayerIndex,
            Is.EqualTo(1 - winner));

        Assert.That(
            record.Loser,
            Is.SameAs(record.GetParticipant(1 - winner)));
    }

    [TestCase(0, 0, true)]
    [TestCase(0, 1, false)]
    [TestCase(1, 0, false)]
    [TestCase(1, 1, true)]
    public void IsWinner_ReturnsExpectedResult(
        int winner,
        int playerIndex,
        bool expected)
    {
        var record = Create(winner: winner);

        Assert.That(
            record.IsWinner(playerIndex),
            Is.EqualTo(expected));
    }

    // Participant lookup

    [TestCase(0)]
    [TestCase(1)]
    public void GetParticipant_ReturnsCorrectRecord(
        int playerIndex)
    {
        var record = Create();

        var expected = playerIndex == 0
            ? record.Metadata.PlayerOne
            : record.Metadata.PlayerTwo;

        Assert.That(
            record.GetParticipant(playerIndex),
            Is.SameAs(expected));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void GetStatistics_ReturnsCorrectRecord(
        int playerIndex)
    {
        var record = Create();

        var expected = playerIndex == 0
            ? record.PlayerOneStatistics
            : record.PlayerTwoStatistics;

        Assert.That(
            record.GetStatistics(playerIndex),
            Is.SameAs(expected));
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void GetParticipant_RejectsInvalidIndex(int index)
    {
        var record = Create();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            record.GetParticipant(index));
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void GetStatistics_RejectsInvalidIndex(int index)
    {
        var record = Create();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            record.GetStatistics(index));
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void IsWinner_RejectsInvalidIndex(int index)
    {
        var record = Create();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            record.IsWinner(index));
    }
}