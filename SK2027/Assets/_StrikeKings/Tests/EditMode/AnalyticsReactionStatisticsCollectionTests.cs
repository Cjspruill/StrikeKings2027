using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsReactionStatisticsCollectionTests
{
    private static AnalyticsReactionStatistics Create(
        int playerIndex = 0)
    {
        return new AnalyticsReactionStatistics(
            playerIndex,
            10, 5, 2, 2, 1, 5, 4);
    }

    [Test]
    public void Empty_ContainsNoRecords()
    {
        var collection =
            AnalyticsReactionStatisticsCollection.Empty;

        Assert.That(collection.Count, Is.Zero);
        Assert.That(collection.Records, Is.Empty);
    }

    [Test]
    public void Constructor_RejectsNullSource()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new AnalyticsReactionStatisticsCollection(null));
    }

    [Test]
    public void Constructor_AcceptsEmptySource()
    {
        var collection =
            new AnalyticsReactionStatisticsCollection(
                Array.Empty<AnalyticsReactionStatistics>());

        Assert.That(collection.Count, Is.Zero);
    }

    [Test]
    public void Constructor_RejectsNullRecord()
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsReactionStatisticsCollection(
                new AnalyticsReactionStatistics[]
                {
                    Create(),
                    null
                }));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_RejectsDuplicatePlayer(
        int playerIndex)
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsReactionStatisticsCollection(
                new[]
                {
                    Create(playerIndex),
                    Create(playerIndex)
                }));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_AcceptsSingleParticipant(
        int playerIndex)
    {
        var record = Create(playerIndex);

        var collection =
            new AnalyticsReactionStatisticsCollection(
                new[] { record });

        Assert.That(collection.Count, Is.EqualTo(1));
        Assert.That(collection.Records[0], Is.SameAs(record));
    }

    [Test]
    public void Constructor_AcceptsBothParticipants()
    {
        var collection =
            new AnalyticsReactionStatisticsCollection(
                new[]
                {
                    Create(0),
                    Create(1)
                });

        Assert.That(collection.Count, Is.EqualTo(2));
    }

    [Test]
    public void Constructor_SortsByPlayerIndex()
    {
        var first = Create(0);
        var second = Create(1);

        var collection =
            new AnalyticsReactionStatisticsCollection(
                new[] { second, first });

        Assert.That(collection.Records[0], Is.SameAs(first));
        Assert.That(collection.Records[1], Is.SameAs(second));
    }

    [Test]
    public void Constructor_DoesNotReorderSource()
    {
        var first = Create(1);
        var second = Create(0);

        var source = new[] { first, second };

        var collection =
            new AnalyticsReactionStatisticsCollection(source);

        Assert.That(source[0], Is.SameAs(first));
        Assert.That(collection.Records[0], Is.SameAs(second));
    }

    [Test]
    public void Constructor_SnapshotsSourceList()
    {
        var record = Create();

        var source = new List<AnalyticsReactionStatistics>
        {
            record
        };

        var collection =
            new AnalyticsReactionStatisticsCollection(source);

        source.Clear();

        Assert.That(collection.Count, Is.EqualTo(1));
        Assert.That(collection.Records[0], Is.SameAs(record));
    }

    [Test]
    public void Constructor_SnapshotsSourceArray()
    {
        var record = Create();
        var source = new[] { record };

        var collection =
            new AnalyticsReactionStatisticsCollection(source);

        source[0] = Create(1);

        Assert.That(collection.Records[0], Is.SameAs(record));
    }

    [Test]
    public void Records_CannotBeModified()
    {
        var collection =
            new AnalyticsReactionStatisticsCollection(
                new[] { Create() });

        var list =
            (IList<AnalyticsReactionStatistics>)collection.Records;

        Assert.That(list.IsReadOnly, Is.True);

        Assert.Throws<NotSupportedException>(() =>
            list.Add(Create(1)));

        Assert.Throws<NotSupportedException>(() =>
            list[0] = Create(1));

        Assert.Throws<NotSupportedException>(() =>
            list.Clear());
    }

    [TestCase(0)]
    [TestCase(1)]
    public void TryGetStatistics_ReturnsMatchingRecord(
        int playerIndex)
    {
        var record = Create(playerIndex);

        var collection =
            new AnalyticsReactionStatisticsCollection(
                new[] { record });

        Assert.That(
            collection.TryGetStatistics(
                playerIndex,
                out var result),
            Is.True);

        Assert.That(result, Is.SameAs(record));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void TryGetStatistics_EmptyCollectionReturnsFalse(
        int playerIndex)
    {
        Assert.That(
            AnalyticsReactionStatisticsCollection.Empty
                .TryGetStatistics(playerIndex, out var result),
            Is.False);

        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryGetStatistics_MissingPlayerReturnsFalse()
    {
        var collection =
            new AnalyticsReactionStatisticsCollection(
                new[] { Create(0) });

        Assert.That(
            collection.TryGetStatistics(1, out var result),
            Is.False);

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
            AnalyticsReactionStatisticsCollection.Empty
                .TryGetStatistics(playerIndex, out _));
    }

    [Test]
    public void TryGetStatistics_DistinguishesMissingFromZero()
    {
        var zeroRecord = new AnalyticsReactionStatistics(
            0, 0, 0, 0, 0, 0, 0, 0);

        var collection =
            new AnalyticsReactionStatisticsCollection(
                new[] { zeroRecord });

        Assert.That(
            collection.TryGetStatistics(0, out var first),
            Is.True);

        Assert.That(first.WindowsOffered, Is.Zero);

        Assert.That(
            collection.TryGetStatistics(1, out var second),
            Is.False);

        Assert.That(second, Is.Null);
    }
}