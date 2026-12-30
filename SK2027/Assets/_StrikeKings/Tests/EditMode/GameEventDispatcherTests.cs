using System;
using NUnit.Framework;
using StrikeKings.Core;

public class GameEventDispatcherTests
{
    private static readonly Guid MatchId =
        new Guid("12345678-1234-1234-1234-123456789012");

    private static readonly Guid OtherMatchId =
        new Guid("87654321-4321-4321-4321-210987654321");

    private static GameEventDispatcher CreateDispatcher()
    {
        return new GameEventDispatcher(MatchId);
    }

    private static GameplayEvent PublishBoundaryEvent(
        GameEventDispatcher dispatcher)
    {
        return dispatcher.Publish(
            GameplayEventType.TurnStarted,
            1,
            1);
    }

    [Test]
    public void Constructor_PreservesMatchIdentity()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.MatchId,
            Is.EqualTo(MatchId));
    }

    [Test]
    public void Constructor_RejectsEmptyMatchIdentity()
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                new GameEventDispatcher(Guid.Empty));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("matchId"));
    }

    [Test]
    public void Constructor_DefaultsToZeroPublishedEvents()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.PublishedEventCount,
            Is.Zero);
    }

    [Test]
    public void Constructor_DefaultsToZeroSequence()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.LastPublishedSequenceNumber,
            Is.Zero);
    }

    [Test]
    public void Constructor_DefaultsToNoLastPublishedEvent()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.Null);
    }

    [Test]
    public void Constructor_DefaultsToNoPublishedEvents()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.HasPublishedEvents,
            Is.False);
    }

    [Test]
    public void Constructor_DefaultsToAvailableSequence()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.IsSequenceExhausted,
            Is.False);
    }

    [Test]
    public void Publish_AssignsMatchIdentity()
    {
        var dispatcher = CreateDispatcher();

        var gameplayEvent =
            PublishBoundaryEvent(dispatcher);

        Assert.That(
            gameplayEvent.MatchId,
            Is.EqualTo(MatchId));
    }

    [Test]
    public void Publish_AssignsFirstSequenceNumber()
    {
        var dispatcher = CreateDispatcher();

        var gameplayEvent =
            PublishBoundaryEvent(dispatcher);

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(1L));
    }

    [Test]
    public void Publish_IncrementsPublishedEventCount()
    {
        var dispatcher = CreateDispatcher();

        PublishBoundaryEvent(dispatcher);

        Assert.That(
            dispatcher.PublishedEventCount,
            Is.EqualTo(1L));
    }

    [Test]
    public void Publish_UpdatesLastPublishedSequence()
    {
        var dispatcher = CreateDispatcher();

        PublishBoundaryEvent(dispatcher);

        Assert.That(
            dispatcher.LastPublishedSequenceNumber,
            Is.EqualTo(1L));
    }

    [Test]
    public void Publish_UpdatesLastPublishedEvent()
    {
        var dispatcher = CreateDispatcher();

        var gameplayEvent =
            PublishBoundaryEvent(dispatcher);

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void Publish_UpdatesHasPublishedEvents()
    {
        var dispatcher = CreateDispatcher();

        PublishBoundaryEvent(dispatcher);

        Assert.That(
            dispatcher.HasPublishedEvents,
            Is.True);
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(100)]
    [TestCase(1000)]
    public void Publish_ProducesConsecutiveSequences(
        int count)
    {
        var dispatcher = CreateDispatcher();

        for (int i = 1; i <= count; i++)
        {
            var gameplayEvent =
                PublishBoundaryEvent(dispatcher);

            Assert.That(
                gameplayEvent.SequenceNumber,
                Is.EqualTo((long)i));

            Assert.That(
                dispatcher.PublishedEventCount,
                Is.EqualTo((long)i));

            Assert.That(
                dispatcher.LastPublishedSequenceNumber,
                Is.EqualTo((long)i));
        }
    }

    [Test]
    public void Publish_PreservesEventInformation()
    {
        var dispatcher = CreateDispatcher();

        var payload =
            new CardGameplayEventPayload("CardA", 42);

        var gameplayEvent = dispatcher.Publish(
            GameplayEventType.CardPlayed,
            7,
            4,
            sourcePlayerIndex: 0,
            targetPlayerIndex: 1,
            payload: payload);

        Assert.That(
            gameplayEvent.EventType,
            Is.EqualTo(GameplayEventType.CardPlayed));

        Assert.That(
            gameplayEvent.TurnNumber,
            Is.EqualTo(7));

        Assert.That(
            gameplayEvent.RoundNumber,
            Is.EqualTo(4));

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

    [TestCase(GameplayEventType.TurnStarted)]
    [TestCase(GameplayEventType.TurnCompleted)]
    [TestCase(GameplayEventType.RoundStarted)]
    [TestCase(GameplayEventType.RoundCompleted)]
    public void Publish_SupportsPayloadlessEvents(
        GameplayEventType eventType)
    {
        var dispatcher = CreateDispatcher();

        var gameplayEvent = dispatcher.Publish(
            eventType,
            1,
            1);

        Assert.That(
            gameplayEvent.HasPayload,
            Is.False);

        Assert.That(
            gameplayEvent.Payload,
            Is.Null);
    }

    [Test]
    public void Publish_SupportsOptionalParticipants()
    {
        var dispatcher = CreateDispatcher();

        var gameplayEvent =
            PublishBoundaryEvent(dispatcher);

        Assert.That(
            gameplayEvent.HasSourcePlayer,
            Is.False);

        Assert.That(
            gameplayEvent.HasTargetPlayer,
            Is.False);
    }

    [TestCase(GameplayEventType.None)]
    [TestCase((GameplayEventType)(-1))]
    [TestCase((GameplayEventType)9999)]
    public void Publish_RejectsInvalidEventType(
        GameplayEventType eventType)
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            dispatcher.Publish(
                eventType,
                1,
                1));

        AssertUnpublishedState(dispatcher);
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Publish_RejectsInvalidTurnNumber(
        int turnNumber)
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            dispatcher.Publish(
                GameplayEventType.TurnStarted,
                turnNumber,
                1));

        AssertUnpublishedState(dispatcher);
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Publish_RejectsInvalidRoundNumber(
        int roundNumber)
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            dispatcher.Publish(
                GameplayEventType.TurnStarted,
                1,
                roundNumber));

        AssertUnpublishedState(dispatcher);
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void Publish_RejectsInvalidSourcePlayer(
        int playerIndex)
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            dispatcher.Publish(
                GameplayEventType.TurnStarted,
                1,
                1,
                sourcePlayerIndex: playerIndex));

        AssertUnpublishedState(dispatcher);
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void Publish_RejectsInvalidTargetPlayer(
        int playerIndex)
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            dispatcher.Publish(
                GameplayEventType.TurnStarted,
                1,
                1,
                targetPlayerIndex: playerIndex));

        AssertUnpublishedState(dispatcher);
    }

    [Test]
    public void Publish_RejectsMissingRequiredPayload()
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.CardDrawn,
                1,
                1));

        AssertUnpublishedState(dispatcher);
    }

    [Test]
    public void Publish_RejectsIncompatiblePayload()
    {
        var dispatcher = CreateDispatcher();

        var payload =
            new ResourceGameplayEventPayload(5, 10);

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.CardDrawn,
                1,
                1,
                payload: payload));

        AssertUnpublishedState(dispatcher);
    }

    [Test]
    public void Publish_RejectsIncorrectResourceDirection()
    {
        var dispatcher = CreateDispatcher();

        var payload =
            new ResourceGameplayEventPayload(5, 10);

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.EnergySpent,
                1,
                1,
                payload: payload));

        AssertUnpublishedState(dispatcher);
    }

    [Test]
    public void Publish_RejectsIncorrectNowOrNeverOutcome()
    {
        var dispatcher = CreateDispatcher();

        var payload =
            new NowOrNeverGameplayEventPayload(
                1, 5, 2, 3);

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.NowOrNeverSucceeded,
                1,
                1,
                payload: payload));

        AssertUnpublishedState(dispatcher);
    }

    [Test]
    public void FailedPublication_PreservesPreviousState()
    {
        var dispatcher = CreateDispatcher();

        var previous =
            PublishBoundaryEvent(dispatcher);

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.CardDrawn,
                1,
                1));

        Assert.That(
            dispatcher.PublishedEventCount,
            Is.EqualTo(1L));

        Assert.That(
            dispatcher.LastPublishedSequenceNumber,
            Is.EqualTo(1L));

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.SameAs(previous));

        Assert.That(
            dispatcher.HasPublishedEvents,
            Is.True);
    }

    [Test]
    public void FailedPublication_DoesNotIntroduceSequenceGap()
    {
        var dispatcher = CreateDispatcher();

        var first =
            PublishBoundaryEvent(dispatcher);

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.CardDrawn,
                1,
                1));

        var second =
            PublishBoundaryEvent(dispatcher);

        Assert.That(
            first.SequenceNumber,
            Is.EqualTo(1L));

        Assert.That(
            second.SequenceNumber,
            Is.EqualTo(2L));

        Assert.That(
            dispatcher.PublishedEventCount,
            Is.EqualTo(2L));
    }

    [Test]
    public void RepeatedFailures_DoNotConsumeSequences()
    {
        var dispatcher = CreateDispatcher();

        for (int i = 0; i < 10; i++)
        {
            Assert.Throws<ArgumentException>(() =>
                dispatcher.Publish(
                    GameplayEventType.CardDrawn,
                    1,
                    1));
        }

        AssertUnpublishedState(dispatcher);

        var gameplayEvent =
            PublishBoundaryEvent(dispatcher);

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(1L));
    }

    [Test]
    public void Publish_ReplacesLastPublishedEvent()
    {
        var dispatcher = CreateDispatcher();

        var first =
            PublishBoundaryEvent(dispatcher);

        var second =
            PublishBoundaryEvent(dispatcher);

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.SameAs(second));

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.Not.SameAs(first));
    }

    [Test]
    public void Publish_DoesNotModifyPreviousEvents()
    {
        var dispatcher = CreateDispatcher();

        var first = dispatcher.Publish(
            GameplayEventType.TurnStarted,
            1,
            1,
            sourcePlayerIndex: 0);

        dispatcher.Publish(
            GameplayEventType.TurnCompleted,
            1,
            1,
            sourcePlayerIndex: 0);

        dispatcher.Publish(
            GameplayEventType.TurnStarted,
            2,
            1,
            sourcePlayerIndex: 1);

        Assert.That(
            first.SequenceNumber,
            Is.EqualTo(1L));

        Assert.That(
            first.EventType,
            Is.EqualTo(GameplayEventType.TurnStarted));

        Assert.That(
            first.TurnNumber,
            Is.EqualTo(1));

        Assert.That(
            first.SourcePlayerIndex,
            Is.EqualTo(0));
    }

    [Test]
    public void SeparateMatches_MaintainIndependentState()
    {
        var first =
            new GameEventDispatcher(MatchId);

        var second =
            new GameEventDispatcher(OtherMatchId);

        PublishBoundaryEvent(first);
        PublishBoundaryEvent(first);

        AssertUnpublishedState(second);

        var gameplayEvent =
            PublishBoundaryEvent(second);

        Assert.That(
            gameplayEvent.MatchId,
            Is.EqualTo(OtherMatchId));

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(1L));

        Assert.That(
            first.PublishedEventCount,
            Is.EqualTo(2L));

        Assert.That(
            second.PublishedEventCount,
            Is.EqualTo(1L));
    }

    [Test]
    public void FailedPublication_DoesNotAffectOtherMatches()
    {
        var first =
            new GameEventDispatcher(MatchId);

        var second =
            new GameEventDispatcher(OtherMatchId);

        var previous =
            PublishBoundaryEvent(second);

        Assert.Throws<ArgumentException>(() =>
            first.Publish(
                GameplayEventType.CardDrawn,
                1,
                1));

        AssertUnpublishedState(first);

        Assert.That(
            second.PublishedEventCount,
            Is.EqualTo(1L));

        Assert.That(
            second.LastPublishedEvent,
            Is.SameAs(previous));
    }

    [Test]
    public void Publish_SupportsMixedEventTypes()
    {
        var dispatcher = CreateDispatcher();

        var started = dispatcher.Publish(
            GameplayEventType.MatchStarted,
            0,
            0,
            payload: new MatchStartedGameplayEventPayload(
                12345,
                "PvE",
                0,
                "FighterA",
                "FighterB"));

        var turn = dispatcher.Publish(
            GameplayEventType.TurnStarted,
            1,
            1,
            sourcePlayerIndex: 0);

        var drawn = dispatcher.Publish(
            GameplayEventType.CardDrawn,
            1,
            1,
            sourcePlayerIndex: 0,
            payload: new CardGameplayEventPayload(
                "CardA", 1));

        var energy = dispatcher.Publish(
            GameplayEventType.EnergyGained,
            1,
            1,
            sourcePlayerIndex: 0,
            payload: new ResourceGameplayEventPayload(
                0, 2));

        Assert.That(started.SequenceNumber, Is.EqualTo(1L));
        Assert.That(turn.SequenceNumber, Is.EqualTo(2L));
        Assert.That(drawn.SequenceNumber, Is.EqualTo(3L));
        Assert.That(energy.SequenceNumber, Is.EqualTo(4L));

        Assert.That(
            dispatcher.PublishedEventCount,
            Is.EqualTo(4L));

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.SameAs(energy));
    }

    [Test]
    public void Publish_DoesNotExhaustNormalSequence()
    {
        var dispatcher = CreateDispatcher();

        for (int i = 0; i < 1000; i++)
            PublishBoundaryEvent(dispatcher);

        Assert.That(
            dispatcher.IsSequenceExhausted,
            Is.False);
    }

    private static void AssertUnpublishedState(
        GameEventDispatcher dispatcher)
    {
        Assert.That(
            dispatcher.PublishedEventCount,
            Is.Zero);

        Assert.That(
            dispatcher.LastPublishedSequenceNumber,
            Is.Zero);

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.Null);

        Assert.That(
            dispatcher.HasPublishedEvents,
            Is.False);

        Assert.That(
            dispatcher.IsSequenceExhausted,
            Is.False);
    }
}