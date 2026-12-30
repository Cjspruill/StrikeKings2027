using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsEffectStatisticsCollectionTests
{
    private static AnalyticsEffectStatistics Create(
        int playerIndex = 0,
        string effectId = "EffectA")
    {
        return new AnalyticsEffectStatistics(
            playerIndex,
            effectId,
            3, 2, 5, 1, 1, 1);
    }

    [Test]
    public void Empty_ContainsNoRecords()
    {
        var collection =
            AnalyticsEffectStatisticsCollection.Empty;

        Assert.That(collection.Count, Is.Zero);
        Assert.That(collection.Records, Is.Empty);
    }

    [Test]
    public void Constructor_RejectsNullSource()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new AnalyticsEffectStatisticsCollection(null));
    }

    [Test]
    public void Constructor_AcceptsEmptySource()
    {
        var collection =
            new AnalyticsEffectStatisticsCollection(
                Array.Empty<AnalyticsEffectStatistics>());

        Assert.That(collection.Count, Is.Zero);
    }

    [Test]
    public void Constructor_RejectsNullRecord()
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsEffectStatisticsCollection(
                new AnalyticsEffectStatistics[]
                {
                    Create(),
                    null
                }));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_RejectsDuplicateKey(int playerIndex)
    {
        Assert.Throws<ArgumentException>(() =>
            new AnalyticsEffectStatisticsCollection(
                new[]
                {
                    Create(playerIndex),
                    Create(playerIndex)
                }));
    }

    [Test]
    public void Constructor_AllowsIdenticalEffectsForDifferentPlayers()
    {
        var collection =
            new AnalyticsEffectStatisticsCollection(
                new[]
                {
                    Create(0),
                    Create(1)
                });

        Assert.That(collection.Count, Is.EqualTo(2));
    }

    [Test]
    public void Constructor_AllowsDifferentEffectsForSamePlayer()
    {
        var collection =
            new AnalyticsEffectStatisticsCollection(
                new[]
                {
                    Create(0, "EffectA"),
                    Create(0, "EffectB")
                });

        Assert.That(collection.Count, Is.EqualTo(2));
    }

    [Test]
    public void Constructor_UsesCaseSensitiveIdentifiers()
    {
        var collection =
            new AnalyticsEffectStatisticsCollection(
                new[]
                {
                    Create(0, "EffectA"),
                    Create(0, "effecta")
                });

        Assert.That(collection.Count, Is.EqualTo(2));
    }

    [Test]
    public void Constructor_SortsByPlayerThenEffectId()
    {
        var first = Create(0, "EffectA");
        var second = Create(0, "EffectB");
        var third = Create(1, "EffectA");
        var fourth = Create(1, "EffectB");

        var collection =
            new AnalyticsEffectStatisticsCollection(
                new[] { fourth, second, third, first });

        Assert.That(
            collection.Records,
            Is.EqualTo(new[] { first, second, third, fourth }));
    }

    [Test]
    public void Constructor_DoesNotReorderSource()
    {
        var first = Create(1);
        var second = Create(0);

        var source = new[] { first, second };

        var collection =
            new AnalyticsEffectStatisticsCollection(source);

        Assert.That(source[0], Is.SameAs(first));
        Assert.That(collection.Records[0], Is.SameAs(second));
    }

    [Test]
    public void Constructor_SnapshotsSourceList()
    {
        var record = Create();

        var source = new List<AnalyticsEffectStatistics>
        {
            record
        };

        var collection =
            new AnalyticsEffectStatisticsCollection(source);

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
            new AnalyticsEffectStatisticsCollection(source);

        source[0] = Create(1);

        Assert.That(collection.Records[0], Is.SameAs(record));
    }

    [Test]
    public void Records_CannotBeModified()
    {
        var collection =
            new AnalyticsEffectStatisticsCollection(
                new[] { Create() });

        var list =
            (IList<AnalyticsEffectStatistics>)collection.Records;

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
            new AnalyticsEffectStatisticsCollection(
                new[] { record });

        Assert.That(
            collection.TryGetStatistics(
                playerIndex,
                "EffectA",
                out var result),
            Is.True);

        Assert.That(result, Is.SameAs(record));
    }

    [TestCase(0, "EffectB")]
    [TestCase(1, "EffectA")]
    [TestCase(0, "effecta")]
    public void TryGetStatistics_MissingKeyReturnsFalse(
        int playerIndex,
        string effectId)
    {
        var collection =
            new AnalyticsEffectStatisticsCollection(
                new[] { Create() });

        Assert.That(
            collection.TryGetStatistics(
                playerIndex,
                effectId,
                out var result),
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
            AnalyticsEffectStatisticsCollection.Empty
                .TryGetStatistics(
                    playerIndex, "EffectA", out _));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void TryGetStatistics_RejectsInvalidEffectId(
        string effectId)
    {
        Assert.Throws<ArgumentException>(() =>
            AnalyticsEffectStatisticsCollection.Empty
                .TryGetStatistics(0, effectId, out _));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void GetPlayerStatistics_ReturnsRequestedPlayer(
        int playerIndex)
    {
        var collection =
            new AnalyticsEffectStatisticsCollection(
                new[]
                {
                    Create(0, "EffectB"),
                    Create(1, "EffectB"),
                    Create(0, "EffectA"),
                    Create(1, "EffectA")
                });

        var result =
            collection.GetPlayerStatistics(playerIndex);

        Assert.That(result.Count, Is.EqualTo(2));

        Assert.That(
            result[0].PlayerIndex,
            Is.EqualTo(playerIndex));

        Assert.That(
            result[1].PlayerIndex,
            Is.EqualTo(playerIndex));

        Assert.That(result[0].EffectId, Is.EqualTo("EffectA"));
        Assert.That(result[1].EffectId, Is.EqualTo("EffectB"));
    }

    [Test]
    public void GetPlayerStatistics_MissingPlayerReturnsEmpty()
    {
        var collection =
            new AnalyticsEffectStatisticsCollection(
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
            AnalyticsEffectStatisticsCollection.Empty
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
            AnalyticsEffectStatisticsCollection.Empty
                .GetPlayerStatistics(playerIndex));
    }

    [Test]
    public void GetPlayerStatistics_ReturnsReadOnlyCollection()
    {
        var collection =
            new AnalyticsEffectStatisticsCollection(
                new[] { Create() });

        var result =
            (IList<AnalyticsEffectStatistics>)
                collection.GetPlayerStatistics(0);

        Assert.That(result.IsReadOnly, Is.True);

        Assert.Throws<NotSupportedException>(() =>
            result.Clear());

        Assert.That(collection.Count, Is.EqualTo(1));
    }
}