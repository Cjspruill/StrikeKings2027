using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsMatchRecordEffectReactionTests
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

    private static AnalyticsEffectStatistics CreateEffect(
        int playerIndex)
    {
        return new AnalyticsEffectStatistics(
            playerIndex,
            "TestEffect",
            3, 2, 5, 1, 1, 1);
    }

    private static AnalyticsReactionStatistics CreateReaction(
        int playerIndex)
    {
        return new AnalyticsReactionStatistics(
            playerIndex,
            10, 5, 2, 2, 1, 5, 4);
    }

    private static AnalyticsCardStatisticsCollection CreateCards()
    {
        return new AnalyticsCardStatisticsCollection(
            new[]
            {
                new AnalyticsCardStatistics(
                    0,
                    "TestCard",
                    10, 8, 10, 8, 8, 6, 2, 30, 12)
            });
    }

    private static AnalyticsMatchRecord Create(
        AnalyticsEffectStatisticsCollection effects,
        AnalyticsReactionStatisticsCollection reactions)
    {
        return new AnalyticsMatchRecord(
            Guid.NewGuid(),
            12345,
            CreateMetadata(),
            CreateOutcome(),
            CreateStats(0),
            CreateStats(1),
            CreateCards(),
            effects,
            reactions);
    }

    [Test]
    public void SixParameterConstructor_UsesEmptyCollections()
    {
        var record = new AnalyticsMatchRecord(
            Guid.NewGuid(),
            12345,
            CreateMetadata(),
            CreateOutcome(),
            CreateStats(0),
            CreateStats(1));

        Assert.That(record.CardStatistics.Count, Is.Zero);
        Assert.That(record.EffectStatistics.Count, Is.Zero);
        Assert.That(record.ReactionStatistics.Count, Is.Zero);
    }

    [Test]
    public void SevenParameterConstructor_PreservesCardStatistics()
    {
        var cards = CreateCards();

        var record = new AnalyticsMatchRecord(
            Guid.NewGuid(),
            12345,
            CreateMetadata(),
            CreateOutcome(),
            CreateStats(0),
            CreateStats(1),
            cards);

        Assert.That(record.CardStatistics, Is.SameAs(cards));
        Assert.That(record.EffectStatistics.Count, Is.Zero);
        Assert.That(record.ReactionStatistics.Count, Is.Zero);
    }

    [Test]
    public void Constructor_RejectsNullEffectStatistics()
    {
        var exception =
            Assert.Throws<ArgumentNullException>(() =>
                Create(
                    null,
                    AnalyticsReactionStatisticsCollection.Empty));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("effectStatistics"));
    }

    [Test]
    public void Constructor_RejectsNullReactionStatistics()
    {
        var exception =
            Assert.Throws<ArgumentNullException>(() =>
                Create(
                    AnalyticsEffectStatisticsCollection.Empty,
                    null));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("reactionStatistics"));
    }

    [Test]
    public void Constructor_AcceptsEmptyCollections()
    {
        var record = Create(
            AnalyticsEffectStatisticsCollection.Empty,
            AnalyticsReactionStatisticsCollection.Empty);

        Assert.That(record.EffectStatistics.Count, Is.Zero);
        Assert.That(record.ReactionStatistics.Count, Is.Zero);
    }

    [Test]
    public void Constructor_PreservesAllCollections()
    {
        var effects =
            new AnalyticsEffectStatisticsCollection(
                new[] { CreateEffect(0), CreateEffect(1) });

        var reactions =
            new AnalyticsReactionStatisticsCollection(
                new[] { CreateReaction(0), CreateReaction(1) });

        var record = Create(effects, reactions);

        Assert.That(record.CardStatistics.Count, Is.EqualTo(1));

        Assert.That(
            record.EffectStatistics,
            Is.SameAs(effects));

        Assert.That(
            record.ReactionStatistics,
            Is.SameAs(reactions));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void EffectStatistics_SupportsParticipantLookup(
        int playerIndex)
    {
        var effect = CreateEffect(playerIndex);

        var record = Create(
            new AnalyticsEffectStatisticsCollection(
                new[] { effect }),
            AnalyticsReactionStatisticsCollection.Empty);

        Assert.That(
            record.EffectStatistics.TryGetStatistics(
                playerIndex,
                "TestEffect",
                out var result),
            Is.True);

        Assert.That(result, Is.SameAs(effect));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ReactionStatistics_SupportsParticipantLookup(
        int playerIndex)
    {
        var reaction = CreateReaction(playerIndex);

        var record = Create(
            AnalyticsEffectStatisticsCollection.Empty,
            new AnalyticsReactionStatisticsCollection(
                new[] { reaction }));

        Assert.That(
            record.ReactionStatistics.TryGetStatistics(
                playerIndex,
                out var result),
            Is.True);

        Assert.That(result, Is.SameAs(reaction));
    }

    [Test]
    public void Collections_RemainIndependentOfSources()
    {
        var effectSource = new List<AnalyticsEffectStatistics>
        {
            CreateEffect(0)
        };

        var reactionSource = new List<AnalyticsReactionStatistics>
        {
            CreateReaction(0)
        };

        var record = Create(
            new AnalyticsEffectStatisticsCollection(effectSource),
            new AnalyticsReactionStatisticsCollection(reactionSource));

        effectSource.Clear();
        reactionSource.Clear();

        Assert.That(record.EffectStatistics.Count, Is.EqualTo(1));
        Assert.That(record.ReactionStatistics.Count, Is.EqualTo(1));
    }

    [Test]
    public void SeparateMatches_PreserveIndependentCollections()
    {
        var first = Create(
            new AnalyticsEffectStatisticsCollection(
                new[] { CreateEffect(0) }),
            new AnalyticsReactionStatisticsCollection(
                new[] { CreateReaction(0) }));

        var second = Create(
            new AnalyticsEffectStatisticsCollection(
                new[] { CreateEffect(1) }),
            new AnalyticsReactionStatisticsCollection(
                new[] { CreateReaction(1) }));

        Assert.That(
            first.EffectStatistics.Records[0].PlayerIndex,
            Is.EqualTo(0));

        Assert.That(
            second.EffectStatistics.Records[0].PlayerIndex,
            Is.EqualTo(1));

        Assert.That(
            first.ReactionStatistics.Records[0].PlayerIndex,
            Is.EqualTo(0));

        Assert.That(
            second.ReactionStatistics.Records[0].PlayerIndex,
            Is.EqualTo(1));
    }

    [Test]
    public void Constructor_PreservesExistingMatchProperties()
    {
        var record = Create(
            AnalyticsEffectStatisticsCollection.Empty,
            AnalyticsReactionStatisticsCollection.Empty);

        Assert.That(record.Seed, Is.EqualTo(12345));
        Assert.That(record.Winner.PlayerIndex, Is.EqualTo(0));
        Assert.That(record.Loser.PlayerIndex, Is.EqualTo(1));

        Assert.That(
            record.Duration,
            Is.EqualTo(TimeSpan.FromMinutes(5)));

        Assert.That(
            record.SchemaVersion,
            Is.EqualTo(
                AnalyticsMatchRecord.CurrentSchemaVersion));

        Assert.That(
            record.PlayerOneStatistics.AttacksAttempted,
            Is.EqualTo(10));
    }
}