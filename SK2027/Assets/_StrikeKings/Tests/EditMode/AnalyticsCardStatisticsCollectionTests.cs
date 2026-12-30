using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsCardStatisticsCollectionTests
{
    private static AnalyticsCardStatistics Create(
        int playerIndex = 0,
        string cardId = "CardA")
    {
        return new AnalyticsCardStatistics(
            playerIndex,
            cardId,
            10,
            8,
            10,
            8,
            8,
            6,
            2,
            30,
            12);
    }

    [Test]
    public void Empty_ContainsNoRecords()
    {
        var collection =
            AnalyticsCardStatisticsCollection.Empty;

        Assert.That(collection.Count, Is.Zero);
        Assert.That(collection.Records, Is.Empty);
    }

    [Test]
    public void Constructor_RejectsNullSource()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new AnalyticsCardStatisticsCollection(null));
    }

    [Test]
    public void Constructor_AcceptsEmptySource()
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                Array.Empty<AnalyticsCardStatistics>());

        Assert.That(collection.Count, Is.Zero);
    }

    [Test]
    public void Constructor_RejectsNullRecord()
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsCardStatisticsCollection(
                new AnalyticsCardStatistics[]
                {
                    Create(),
                    null
                }));
    }

    [Test]
    public void Constructor_PreservesRecords()
    {
        var first = Create(0, "CardA");
        var second = Create(1, "CardB");

        var collection =
            new AnalyticsCardStatisticsCollection(
                new[] { first, second });

        Assert.That(collection.Count, Is.EqualTo(2));
        Assert.That(collection.Records[0], Is.SameAs(first));
        Assert.That(collection.Records[1], Is.SameAs(second));
    }

    [Test]
    public void Constructor_RejectsDuplicateRecord()
    {
        var record = Create();

        Assert.Throws<ArgumentException>(() =>
            new AnalyticsCardStatisticsCollection(
                new[] { record, record }));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_RejectsDuplicateCompositeKey(
        int playerIndex)
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsCardStatisticsCollection(
                new[]
                {
                    Create(playerIndex, "CardA"),
                    Create(playerIndex, "CardA")
                }));
    }

    [Test]
    public void Constructor_AllowsSameCardForDifferentPlayers()
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                new[]
                {
                    Create(0, "CardA"),
                    Create(1, "CardA")
                });

        Assert.That(collection.Count, Is.EqualTo(2));
    }

    [Test]
    public void Constructor_AllowsDifferentCardsForSamePlayer()
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                new[]
                {
                    Create(0, "CardA"),
                    Create(0, "CardB")
                });

        Assert.That(collection.Count, Is.EqualTo(2));
    }

    [Test]
    public void Constructor_UsesCaseSensitiveIdentifiers()
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                new[]
                {
                    Create(0, "CardA"),
                    Create(0, "carda")
                });

        Assert.That(collection.Count, Is.EqualTo(2));
    }

    [Test]
    public void Constructor_SortsByPlayerThenCardId()
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                new[]
                {
                    Create(1, "CardB"),
                    Create(0, "CardC"),
                    Create(1, "CardA"),
                    Create(0, "CardA")
                });

        Assert.That(collection.Records[0].PlayerIndex,
            Is.EqualTo(0));

        Assert.That(collection.Records[0].CardId,
            Is.EqualTo("CardA"));

        Assert.That(collection.Records[1].CardId,
            Is.EqualTo("CardC"));

        Assert.That(collection.Records[2].PlayerIndex,
            Is.EqualTo(1));

        Assert.That(collection.Records[2].CardId,
            Is.EqualTo("CardA"));

        Assert.That(collection.Records[3].CardId,
            Is.EqualTo("CardB"));
    }

    [Test]
    public void Constructor_DoesNotReorderSource()
    {
        var first = Create(1, "CardB");
        var second = Create(0, "CardA");

        var source = new[] { first, second };

        var collection =
            new AnalyticsCardStatisticsCollection(source);

        Assert.That(source[0], Is.SameAs(first));
        Assert.That(source[1], Is.SameAs(second));

        Assert.That(collection.Records[0], Is.SameAs(second));
    }

    [Test]
    public void Constructor_SnapshotsSourceList()
    {
        var record = Create();

        var source = new List<AnalyticsCardStatistics>
        {
            record
        };

        var collection =
            new AnalyticsCardStatisticsCollection(source);

        source.Clear();
        source.Add(Create(1, "CardB"));

        Assert.That(collection.Count, Is.EqualTo(1));
        Assert.That(collection.Records[0], Is.SameAs(record));
    }

    [Test]
    public void Constructor_SnapshotsSourceArray()
    {
        var record = Create();
        var source = new[] { record };

        var collection =
            new AnalyticsCardStatisticsCollection(source);

        source[0] = Create(1, "CardB");

        Assert.That(collection.Records[0], Is.SameAs(record));
    }

    [Test]
    public void Records_CannotBeModifiedThroughListInterface()
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                new[] { Create() });

        var list =
            (IList<AnalyticsCardStatistics>)collection.Records;

        Assert.That(list.IsReadOnly, Is.True);

        Assert.Throws<NotSupportedException>(() =>
            list.Add(Create(1, "CardB")));

        Assert.Throws<NotSupportedException>(() =>
            list[0] = Create(1, "CardB"));

        Assert.Throws<NotSupportedException>(() =>
            list.Clear());
    }

    [TestCase(0)]
    [TestCase(1)]
    public void TryGetStatistics_ReturnsMatchingRecord(
        int playerIndex)
    {
        var record = Create(playerIndex, "CardA");

        var collection =
            new AnalyticsCardStatisticsCollection(
                new[] { record });

        bool found = collection.TryGetStatistics(
            playerIndex,
            "CardA",
            out var result);

        Assert.That(found, Is.True);
        Assert.That(result, Is.SameAs(record));
    }

    [Test]
    public void TryGetStatistics_DistinguishesPlayers()
    {
        var first = Create(0, "CardA");
        var second = Create(1, "CardA");

        var collection =
            new AnalyticsCardStatisticsCollection(
                new[] { first, second });

        Assert.That(
            collection.TryGetStatistics(
                0, "CardA", out var firstResult),
            Is.True);

        Assert.That(
            collection.TryGetStatistics(
                1, "CardA", out var secondResult),
            Is.True);

        Assert.That(firstResult, Is.SameAs(first));
        Assert.That(secondResult, Is.SameAs(second));
    }

    [TestCase(0, "CardB")]
    [TestCase(1, "CardA")]
    [TestCase(0, "carda")]
    public void TryGetStatistics_MissingKeyReturnsFalse(
        int playerIndex,
        string cardId)
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                new[] { Create() });

        bool found = collection.TryGetStatistics(
            playerIndex,
            cardId,
            out var result);

        Assert.That(found, Is.False);
        Assert.That(result, Is.Null);
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void TryGetStatistics_RejectsInvalidPlayer(
        int playerIndex)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AnalyticsCardStatisticsCollection.Empty
                .TryGetStatistics(
                    playerIndex, "CardA", out _));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void TryGetStatistics_RejectsInvalidCardId(
        string cardId)
    {
        Assert.Throws<ArgumentException>(() =>
            AnalyticsCardStatisticsCollection.Empty
                .TryGetStatistics(0, cardId, out _));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void GetPlayerStatistics_ReturnsOnlyRequestedPlayer(
        int playerIndex)
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                new[]
                {
                    Create(0, "CardB"),
                    Create(1, "CardA"),
                    Create(0, "CardA"),
                    Create(1, "CardB")
                });

        var result =
            collection.GetPlayerStatistics(playerIndex);

        Assert.That(result.Count, Is.EqualTo(2));

        Assert.That(result[0].PlayerIndex,
            Is.EqualTo(playerIndex));

        Assert.That(result[1].PlayerIndex,
            Is.EqualTo(playerIndex));

        Assert.That(result[0].CardId, Is.EqualTo("CardA"));
        Assert.That(result[1].CardId, Is.EqualTo("CardB"));
    }

    [Test]
    public void GetPlayerStatistics_MissingPlayerReturnsEmpty()
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                new[] { Create(0) });

        Assert.That(
            collection.GetPlayerStatistics(1),
            Is.Empty);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void GetPlayerStatistics_EmptyCollectionReturnsEmpty(
        int playerIndex)
    {
        Assert.That(
            AnalyticsCardStatisticsCollection.Empty
                .GetPlayerStatistics(playerIndex),
            Is.Empty);
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void GetPlayerStatistics_RejectsInvalidPlayer(
        int playerIndex)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AnalyticsCardStatisticsCollection.Empty
                .GetPlayerStatistics(playerIndex));
    }

    [Test]
    public void GetPlayerStatistics_ReturnsReadOnlyCollection()
    {
        var collection =
            new AnalyticsCardStatisticsCollection(
                new[] { Create() });

        var result =
            (IList<AnalyticsCardStatistics>)
                collection.GetPlayerStatistics(0);

        Assert.That(result.IsReadOnly, Is.True);

        Assert.Throws<NotSupportedException>(() =>
            result.Clear());

        Assert.That(collection.Count, Is.EqualTo(1));
    }
}