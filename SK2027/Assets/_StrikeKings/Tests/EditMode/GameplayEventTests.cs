using System;
using NUnit.Framework;
using StrikeKings.Core;

public class GameplayEventTests
{
    private static readonly Guid TestMatchId =
        new Guid("12345678-1234-1234-1234-123456789012");

    private static GameplayEvent Create(
        Guid? matchId = null,
        long sequenceNumber = 1,
        GameplayEventType eventType =
            GameplayEventType.TurnStarted,
        int turnNumber = 0,
        int roundNumber = 0,
        int? sourcePlayerIndex = null,
        int? targetPlayerIndex = null,
        GameplayEventPayload payload = null)
    {
        return new GameplayEvent(
            matchId ?? TestMatchId,
            sequenceNumber,
            eventType,
            turnNumber,
            roundNumber,
            sourcePlayerIndex,
            targetPlayerIndex,
            payload);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload =
            new CardGameplayEventPayload("CardA", 42);

        var gameplayEvent = Create(
            sequenceNumber: 15,
            eventType: GameplayEventType.CardPlayed,
            turnNumber: 7,
            roundNumber: 4,
            sourcePlayerIndex: 0,
            targetPlayerIndex: 1,
            payload: payload);

        Assert.That(
            gameplayEvent.MatchId,
            Is.EqualTo(TestMatchId));

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(15L));

        Assert.That(
            gameplayEvent.EventType,
            Is.EqualTo(GameplayEventType.CardPlayed));

        Assert.That(gameplayEvent.TurnNumber, Is.EqualTo(7));
        Assert.That(gameplayEvent.RoundNumber, Is.EqualTo(4));
        Assert.That(gameplayEvent.SourcePlayerIndex, Is.EqualTo(0));
        Assert.That(gameplayEvent.TargetPlayerIndex, Is.EqualTo(1));
        Assert.That(gameplayEvent.Payload, Is.SameAs(payload));
        Assert.That(gameplayEvent.HasPayload, Is.True);
    }

    [Test]
    public void Constructor_RejectsEmptyMatchId()
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                Create(matchId: Guid.Empty));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("matchId"));
    }

    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue)]
    public void Constructor_AcceptsPositiveSequenceNumber(
        long sequenceNumber)
    {
        Assert.That(
            Create(sequenceNumber: sequenceNumber)
                .SequenceNumber,
            Is.EqualTo(sequenceNumber));
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsInvalidSequenceNumber(
        long sequenceNumber)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(sequenceNumber: sequenceNumber));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("sequenceNumber"));
    }

    [TestCase(GameplayEventType.None)]
    [TestCase((GameplayEventType)(-1))]
    [TestCase((GameplayEventType)9999)]
    [TestCase((GameplayEventType)int.MaxValue)]
    public void Constructor_RejectsInvalidEventType(
        GameplayEventType eventType)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(eventType: eventType));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("eventType"));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(100)]
    [TestCase(int.MaxValue)]
    public void Constructor_AcceptsNonNegativeTurnNumber(
        int turnNumber)
    {
        Assert.That(
            Create(turnNumber: turnNumber).TurnNumber,
            Is.EqualTo(turnNumber));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeTurnNumber(
        int turnNumber)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(turnNumber: turnNumber));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("turnNumber"));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(100)]
    [TestCase(int.MaxValue)]
    public void Constructor_AcceptsNonNegativeRoundNumber(
        int roundNumber)
    {
        Assert.That(
            Create(roundNumber: roundNumber).RoundNumber,
            Is.EqualTo(roundNumber));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeRoundNumber(
        int roundNumber)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(roundNumber: roundNumber));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("roundNumber"));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_AcceptsValidSourcePlayer(
        int playerIndex)
    {
        var gameplayEvent = Create(
            sourcePlayerIndex: playerIndex);

        Assert.That(gameplayEvent.HasSourcePlayer, Is.True);

        Assert.That(
            gameplayEvent.SourcePlayerIndex,
            Is.EqualTo(playerIndex));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_AcceptsValidTargetPlayer(
        int playerIndex)
    {
        var gameplayEvent = Create(
            targetPlayerIndex: playerIndex);

        Assert.That(gameplayEvent.HasTargetPlayer, Is.True);

        Assert.That(
            gameplayEvent.TargetPlayerIndex,
            Is.EqualTo(playerIndex));
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsInvalidSourcePlayer(
        int playerIndex)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(sourcePlayerIndex: playerIndex));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("sourcePlayerIndex"));
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsInvalidTargetPlayer(
        int playerIndex)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Create(targetPlayerIndex: playerIndex));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("targetPlayerIndex"));
    }

    [Test]
    public void Constructor_AllowsNoParticipants()
    {
        var gameplayEvent = Create();

        Assert.That(gameplayEvent.HasSourcePlayer, Is.False);
        Assert.That(gameplayEvent.HasTargetPlayer, Is.False);
        Assert.That(gameplayEvent.SourcePlayerIndex, Is.Null);
        Assert.That(gameplayEvent.TargetPlayerIndex, Is.Null);
    }

    [Test]
    public void Constructor_AllowsSourceWithoutTarget()
    {
        var gameplayEvent = Create(
            sourcePlayerIndex: 0);

        Assert.That(gameplayEvent.HasSourcePlayer, Is.True);
        Assert.That(gameplayEvent.HasTargetPlayer, Is.False);
    }

    [Test]
    public void Constructor_AllowsTargetWithoutSource()
    {
        var gameplayEvent = Create(
            targetPlayerIndex: 1);

        Assert.That(gameplayEvent.HasSourcePlayer, Is.False);
        Assert.That(gameplayEvent.HasTargetPlayer, Is.True);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_AllowsSelfTargeting(
        int playerIndex)
    {
        var gameplayEvent = Create(
            sourcePlayerIndex: playerIndex,
            targetPlayerIndex: playerIndex);

        Assert.That(
            gameplayEvent.SourcePlayerIndex,
            Is.EqualTo(gameplayEvent.TargetPlayerIndex));
    }

    [Test]
    public void SeparateEvents_PreserveIndependentSequences()
    {
        var first = Create(sequenceNumber: 1);
        var second = Create(sequenceNumber: 2);

        Assert.That(first.SequenceNumber, Is.EqualTo(1L));
        Assert.That(second.SequenceNumber, Is.EqualTo(2L));
    }

    [Test]
    public void SeparateMatches_PreserveIndependentIdentity()
    {
        var secondId = new Guid(
            "87654321-4321-4321-4321-210987654321");

        var first = Create();
        var second = Create(matchId: secondId);

        Assert.That(
            first.MatchId,
            Is.Not.EqualTo(second.MatchId));

        Assert.That(
            first.SequenceNumber,
            Is.EqualTo(second.SequenceNumber));
    }

    [Test]
    public void PublicProperties_AreReadOnly()
    {
        foreach (var property in
            typeof(GameplayEvent).GetProperties())
        {
            Assert.That(
                property.CanWrite,
                Is.False,
                $"{property.Name} must be immutable.");
        }
    }
}