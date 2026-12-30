using System;
using NUnit.Framework;
using StrikeKings.Core;

public class GameplayEventFactoryTests
{
    private static readonly Guid MatchId =
        new Guid("12345678-1234-1234-1234-123456789012");

    private static readonly Guid OtherMatchId =
        new Guid("87654321-4321-4321-4321-210987654321");

    private static GameplayEventFactory CreateFactory(
        long initialSequence = 0)
    {
        return new GameplayEventFactory(
            MatchId,
            initialSequence);
    }

    private static GameplayEvent CreateBoundaryEvent(
        GameplayEventFactory factory)
    {
        return factory.Create(
            GameplayEventType.TurnStarted,
            1,
            1);
    }

    [Test]
    public void Constructor_PreservesMatchIdentity()
    {
        var factory =
            new GameplayEventFactory(MatchId);

        Assert.That(
            factory.MatchId,
            Is.EqualTo(MatchId));
    }

    [Test]
    public void Constructor_RejectsEmptyMatchIdentity()
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                new GameplayEventFactory(Guid.Empty));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("matchId"));
    }

    [Test]
    public void Constructor_DefaultsToZeroSequence()
    {
        var factory =
            new GameplayEventFactory(MatchId);

        Assert.That(factory.LastSequenceNumber, Is.Zero);
        Assert.That(factory.IsSequenceExhausted, Is.False);
    }

    [TestCase(0L)]
    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue)]
    public void Constructor_PreservesInitialSequence(
        long sequence)
    {
        var factory = CreateFactory(sequence);

        Assert.That(
            factory.LastSequenceNumber,
            Is.EqualTo(sequence));
    }

    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsNegativeSequence(
        long sequence)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CreateFactory(sequence));
    }

    [Test]
    public void Create_AssignsMatchIdentity()
    {
        var factory = CreateFactory();

        var gameplayEvent =
            CreateBoundaryEvent(factory);

        Assert.That(
            gameplayEvent.MatchId,
            Is.EqualTo(MatchId));
    }

    [Test]
    public void Create_AssignsFirstSequenceNumber()
    {
        var factory = CreateFactory();

        var gameplayEvent =
            CreateBoundaryEvent(factory);

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(1L));

        Assert.That(
            factory.LastSequenceNumber,
            Is.EqualTo(1L));
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(100)]
    [TestCase(1000)]
    public void Create_AssignsConsecutiveSequenceNumbers(
        int count)
    {
        var factory = CreateFactory();

        for (int i = 1; i <= count; i++)
        {
            var gameplayEvent =
                CreateBoundaryEvent(factory);

            Assert.That(
                gameplayEvent.SequenceNumber,
                Is.EqualTo((long)i));
        }

        Assert.That(
            factory.LastSequenceNumber,
            Is.EqualTo((long)count));
    }

    [Test]
    public void Create_ContinuesFromInitialSequence()
    {
        var factory = CreateFactory(100);

        var gameplayEvent =
            CreateBoundaryEvent(factory);

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(101L));
    }

    [Test]
    public void Create_PreservesEventInformation()
    {
        var factory = CreateFactory();

        var payload =
            new CardGameplayEventPayload("CardA", 42);

        var gameplayEvent = factory.Create(
            GameplayEventType.CardPlayed,
            7,
            4,
            sourcePlayerIndex: 0,
            targetPlayerIndex: 1,
            payload: payload);

        Assert.That(
            gameplayEvent.EventType,
            Is.EqualTo(GameplayEventType.CardPlayed));

        Assert.That(gameplayEvent.TurnNumber, Is.EqualTo(7));
        Assert.That(gameplayEvent.RoundNumber, Is.EqualTo(4));

        Assert.That(
            gameplayEvent.SourcePlayerIndex,
            Is.EqualTo(0));

        Assert.That(
            gameplayEvent.TargetPlayerIndex,
            Is.EqualTo(1));

        Assert.That(
            gameplayEvent.Payload,
            Is.SameAs(payload));
    }

    [Test]
    public void Create_SupportsPayloadlessBoundaryEvents()
    {
        var factory = CreateFactory();

        var gameplayEvent =
            CreateBoundaryEvent(factory);

        Assert.That(gameplayEvent.HasPayload, Is.False);
        Assert.That(gameplayEvent.Payload, Is.Null);
    }

    [Test]
    public void Create_SupportsOptionalParticipants()
    {
        var factory = CreateFactory();

        var gameplayEvent =
            CreateBoundaryEvent(factory);

        Assert.That(gameplayEvent.HasSourcePlayer, Is.False);
        Assert.That(gameplayEvent.HasTargetPlayer, Is.False);
    }

    [TestCase(GameplayEventType.None)]
    [TestCase((GameplayEventType)(-1))]
    [TestCase((GameplayEventType)9999)]
    public void InvalidEventType_DoesNotConsumeSequence(
        GameplayEventType eventType)
    {
        var factory = CreateFactory();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            factory.Create(eventType, 1, 1));

        Assert.That(factory.LastSequenceNumber, Is.Zero);
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void InvalidTurnNumber_DoesNotConsumeSequence(
        int turnNumber)
    {
        var factory = CreateFactory();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            factory.Create(
                GameplayEventType.TurnStarted,
                turnNumber,
                1));

        Assert.That(factory.LastSequenceNumber, Is.Zero);
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void InvalidRoundNumber_DoesNotConsumeSequence(
        int roundNumber)
    {
        var factory = CreateFactory();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            factory.Create(
                GameplayEventType.TurnStarted,
                1,
                roundNumber));

        Assert.That(factory.LastSequenceNumber, Is.Zero);
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void InvalidSourcePlayer_DoesNotConsumeSequence(
        int playerIndex)
    {
        var factory = CreateFactory();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            factory.Create(
                GameplayEventType.TurnStarted,
                1,
                1,
                sourcePlayerIndex: playerIndex));

        Assert.That(factory.LastSequenceNumber, Is.Zero);
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void InvalidTargetPlayer_DoesNotConsumeSequence(
        int playerIndex)
    {
        var factory = CreateFactory();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            factory.Create(
                GameplayEventType.TurnStarted,
                1,
                1,
                targetPlayerIndex: playerIndex));

        Assert.That(factory.LastSequenceNumber, Is.Zero);
    }

    [Test]
    public void MissingPayload_DoesNotConsumeSequence()
    {
        var factory = CreateFactory();

        Assert.Throws<ArgumentException>(() =>
            factory.Create(
                GameplayEventType.CardDrawn,
                1,
                1));

        Assert.That(factory.LastSequenceNumber, Is.Zero);
    }

    [Test]
    public void IncompatiblePayload_DoesNotConsumeSequence()
    {
        var factory = CreateFactory();

        var payload =
            new ResourceGameplayEventPayload(5, 10);

        Assert.Throws<ArgumentException>(() =>
            factory.Create(
                GameplayEventType.CardDrawn,
                1,
                1,
                payload: payload));

        Assert.That(factory.LastSequenceNumber, Is.Zero);
    }

    [Test]
    public void InvalidResourceDirection_DoesNotConsumeSequence()
    {
        var factory = CreateFactory();

        var payload =
            new ResourceGameplayEventPayload(5, 10);

        Assert.Throws<ArgumentException>(() =>
            factory.Create(
                GameplayEventType.EnergySpent,
                1,
                1,
                payload: payload));

        Assert.That(factory.LastSequenceNumber, Is.Zero);
    }

    [Test]
    public void InvalidOutcome_DoesNotConsumeSequence()
    {
        var factory = CreateFactory();

        var payload =
            new NowOrNeverGameplayEventPayload(
                1, 5, 2, 3);

        Assert.Throws<ArgumentException>(() =>
            factory.Create(
                GameplayEventType.NowOrNeverSucceeded,
                1,
                1,
                payload: payload));

        Assert.That(factory.LastSequenceNumber, Is.Zero);
    }

    [Test]
    public void FailedCreation_DoesNotIntroduceSequenceGap()
    {
        var factory = CreateFactory();

        var first =
            CreateBoundaryEvent(factory);

        Assert.Throws<ArgumentException>(() =>
            factory.Create(
                GameplayEventType.CardDrawn,
                1,
                1));

        var second =
            CreateBoundaryEvent(factory);

        Assert.That(first.SequenceNumber, Is.EqualTo(1L));
        Assert.That(second.SequenceNumber, Is.EqualTo(2L));
    }

    [Test]
    public void RepeatedFailures_DoNotConsumeSequenceNumbers()
    {
        var factory = CreateFactory();

        for (int i = 0; i < 10; i++)
        {
            Assert.Throws<ArgumentException>(() =>
                factory.Create(
                    GameplayEventType.CardDrawn,
                    1,
                    1));
        }

        var gameplayEvent =
            CreateBoundaryEvent(factory);

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(1L));
    }

    [Test]
    public void DifferentMatches_MaintainIndependentSequences()
    {
        var first =
            new GameplayEventFactory(MatchId);

        var second =
            new GameplayEventFactory(OtherMatchId);

        CreateBoundaryEvent(first);
        CreateBoundaryEvent(first);

        var gameplayEvent =
            CreateBoundaryEvent(second);

        Assert.That(
            gameplayEvent.MatchId,
            Is.EqualTo(OtherMatchId));

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(1L));

        Assert.That(
            first.LastSequenceNumber,
            Is.EqualTo(2L));
    }

    [Test]
    public void Create_DoesNotModifyPreviouslyCreatedEvents()
    {
        var factory = CreateFactory();

        var first =
            CreateBoundaryEvent(factory);

        CreateBoundaryEvent(factory);
        CreateBoundaryEvent(factory);

        Assert.That(first.SequenceNumber, Is.EqualTo(1L));

        Assert.That(
            factory.LastSequenceNumber,
            Is.EqualTo(3L));
    }

    [Test]
    public void Create_AllowsFinalAvailableSequence()
    {
        var factory =
            CreateFactory(long.MaxValue - 1);

        var gameplayEvent =
            CreateBoundaryEvent(factory);

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(long.MaxValue));

        Assert.That(factory.IsSequenceExhausted, Is.True);
    }

    [Test]
    public void Create_RejectsExhaustedSequence()
    {
        var factory =
            CreateFactory(long.MaxValue);

        Assert.Throws<InvalidOperationException>(() =>
            CreateBoundaryEvent(factory));

        Assert.That(
            factory.LastSequenceNumber,
            Is.EqualTo(long.MaxValue));
    }

    [Test]
    public void FailedCreation_PreservesFinalAvailableSequence()
    {
        var factory =
            CreateFactory(long.MaxValue - 1);

        Assert.Throws<ArgumentException>(() =>
            factory.Create(
                GameplayEventType.CardDrawn,
                1,
                1));

        Assert.That(factory.IsSequenceExhausted, Is.False);

        Assert.That(
            factory.LastSequenceNumber,
            Is.EqualTo(long.MaxValue - 1));

        var gameplayEvent =
            CreateBoundaryEvent(factory);

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(long.MaxValue));

        Assert.That(factory.IsSequenceExhausted, Is.True);
    }

    [Test]
    public void EquivalentInputs_ProduceEquivalentEventData()
    {
        var firstFactory = CreateFactory();
        var secondFactory = CreateFactory();

        var first = firstFactory.Create(
            GameplayEventType.CardDrawn,
            1,
            1,
            sourcePlayerIndex: 0,
            payload: new CardGameplayEventPayload(
                "CardA", 10));

        var second = secondFactory.Create(
            GameplayEventType.CardDrawn,
            1,
            1,
            sourcePlayerIndex: 0,
            payload: new CardGameplayEventPayload(
                "CardA", 10));

        Assert.That(first, Is.Not.SameAs(second));

        Assert.That(
            first.MatchId,
            Is.EqualTo(second.MatchId));

        Assert.That(
            first.SequenceNumber,
            Is.EqualTo(second.SequenceNumber));

        Assert.That(
            first.EventType,
            Is.EqualTo(second.EventType));

        Assert.That(
            first.TurnNumber,
            Is.EqualTo(second.TurnNumber));

        Assert.That(
            first.RoundNumber,
            Is.EqualTo(second.RoundNumber));

        Assert.That(
            first.SourcePlayerIndex,
            Is.EqualTo(second.SourcePlayerIndex));

        var firstPayload =
            first.GetPayload<CardGameplayEventPayload>();

        var secondPayload =
            second.GetPayload<CardGameplayEventPayload>();

        Assert.That(
            firstPayload.CardId,
            Is.EqualTo(secondPayload.CardId));

        Assert.That(
            firstPayload.CardInstanceId,
            Is.EqualTo(secondPayload.CardInstanceId));
    }
}