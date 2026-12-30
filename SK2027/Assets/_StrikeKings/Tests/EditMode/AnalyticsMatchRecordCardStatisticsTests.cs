using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsMatchRecordCardStatisticsTests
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

    private static AnalyticsMatchOutcome CreateOutcome()
    {
        return new AnalyticsMatchOutcome(
            0,
            "DurabilityDepleted",
            10,
            5,
            StartTime.AddMinutes(5));
    }

    private static AnalyticsParticipantStatistics CreateStats(
        int playerIndex)
    {
        return new AnalyticsParticipantStatistics(
            playerIndex,
            25, 3, 10, 6, 4,
            40, 25, 20, 17, 30, 15, 1);
    }

    private static AnalyticsCardStatistics CreateCard(
        int playerIndex,
        string cardId)
    {
        return new AnalyticsCardStatistics(
            playerIndex,
            cardId,
            10, 8, 10, 8, 8, 6, 2, 30, 12);
    }

    private static AnalyticsMatchRecord Create(
        AnalyticsCardStatisticsCollection collection)
    {
        return new AnalyticsMatchRecord(
            Guid.NewGuid(),
            12345,
            CreateMetadata(),
            CreateOutcome(),
            CreateStats(0),
            CreateStats(1),
            collection);
    }

    [Test]
    public void ExistingConstructor_UsesEmptyCardStatistics()
    {
        var record = new AnalyticsMatchRecord(
            Guid.NewGuid(),
            12345,
            CreateMetadata(),
            CreateOutcome(),
            CreateStats(0),
            CreateStats(1));

        Assert.That(record.CardStatistics, Is.Not.Null);
        Assert.That(record.CardStatistics.Count, Is.Zero);
    }

    [Test]
    public void Constructor_RejectsNullCardStatistics()
    {
        var exception =
            Assert.Throws<ArgumentNullException>(() =>
                Create(null));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("cardStatistics"));
    }

    [Test]
    public void Constructor_AcceptsExplicitEmptyCollection()
    {
        var record = Create(
            AnalyticsCardStatisticsCollection.Empty);

        Assert.That(record.CardStatistics.Count, Is.Zero);
    }

    [Test]
    public void Constructor_PreservesCollection()
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                new[]
                {
                    CreateCard(0, "CardA"),
                    CreateCard(1, "CardA")
                });

        var record = Create(collection);

        Assert.That(
            record.CardStatistics,
            Is.SameAs(collection));

        Assert.That(
            record.CardStatistics.Count,
            Is.EqualTo(2));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void CardStatistics_SupportsParticipantLookup(
        int playerIndex)
    {
        var card = CreateCard(playerIndex, "CardA");

        var record = Create(
            new AnalyticsCardStatisticsCollection(
                new[] { card }));

        bool found =
            record.CardStatistics.TryGetStatistics(
                playerIndex,
                "CardA",
                out var result);

        Assert.That(found, Is.True);
        Assert.That(result, Is.SameAs(card));
    }

    [Test]
    public void CardStatistics_RemainIndependentOfSource()
    {
        var card = CreateCard(0, "CardA");

        var source = new List<AnalyticsCardStatistics>
        {
            card
        };

        var record = Create(
            new AnalyticsCardStatisticsCollection(source));

        source.Clear();

        Assert.That(
            record.CardStatistics.Count,
            Is.EqualTo(1));

        Assert.That(
            record.CardStatistics.Records[0],
            Is.SameAs(card));
    }

    [Test]
    public void SeparateMatches_PreserveIndependentCollections()
    {
        var first = Create(
            new AnalyticsCardStatisticsCollection(
                new[] { CreateCard(0, "CardA") }));

        var second = Create(
            new AnalyticsCardStatisticsCollection(
                new[] { CreateCard(1, "CardB") }));

        Assert.That(
            first.CardStatistics.Records[0].CardId,
            Is.EqualTo("CardA"));

        Assert.That(
            second.CardStatistics.Records[0].CardId,
            Is.EqualTo("CardB"));
    }

    [Test]
    public void Constructor_PreservesSchemaVersion()
    {
        var record = Create(
            AnalyticsCardStatisticsCollection.Empty);

        Assert.That(
            record.SchemaVersion,
            Is.EqualTo(
                AnalyticsMatchRecord.CurrentSchemaVersion));
    }

    [Test]
    public void Constructor_PreservesExistingMatchProperties()
    {
        var record = Create(
            new AnalyticsCardStatisticsCollection(
                new[] { CreateCard(0, "CardA") }));

        Assert.That(record.Seed, Is.EqualTo(12345));
        Assert.That(record.Winner.PlayerIndex, Is.EqualTo(0));
        Assert.That(record.Loser.PlayerIndex, Is.EqualTo(1));

        Assert.That(
            record.Duration,
            Is.EqualTo(TimeSpan.FromMinutes(5)));

        Assert.That(
            record.PlayerOneStatistics.AttacksAttempted,
            Is.EqualTo(10));
    }
}