using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchHistoryTests
{
    private static readonly Guid MatchId =
        new Guid("12345678-1234-1234-1234-123456789012");

    private static readonly Guid OtherMatchId =
        new Guid("87654321-4321-4321-4321-210987654321");

    private static MatchHistory CreateHistory()
    {
        return new MatchHistory(MatchId);
    }

    private static GameplayEvent CreateEvent(
        long sequenceNumber = 1,
        Guid? matchId = null,
        GameplayEventType eventType =
            GameplayEventType.TurnStarted,
        int turnNumber = 1,
        int roundNumber = 1,
        int? sourcePlayerIndex = null,
        int? targetPlayerIndex = null,
        GameplayEventPayload payload = null)
    {
        return new GameplayEvent(
            matchId ?? MatchId,
            sequenceNumber,
            eventType,
            turnNumber,
            roundNumber,
            sourcePlayerIndex,
            targetPlayerIndex,
            payload);
    }

    [Test]
    public void Constructor_PreservesMatchIdentity()
    {
        var history = CreateHistory();

        Assert.That(
            history.MatchId,
            Is.EqualTo(MatchId));
    }

    [Test]
    public void Constructor_RejectsEmptyMatchIdentity()
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                new MatchHistory(Guid.Empty));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("matchId"));
    }

    [Test]
    public void Constructor_DefaultsToEmptyHistory()
    {
        var history = CreateHistory();

        Assert.That(history.Count, Is.Zero);
        Assert.That(history.HasEvents, Is.False);
        Assert.That(history.Events, Is.Not.Null);
        Assert.That(history.Events.Count, Is.Zero);
    }

    [Test]
    public void Constructor_DefaultsToNoFirstEvent()
    {
        var history = CreateHistory();

        Assert.That(history.FirstEvent, Is.Null);
    }

    [Test]
    public void Constructor_DefaultsToNoLastEvent()
    {
        var history = CreateHistory();

        Assert.That(history.LastEvent, Is.Null);
    }

    [Test]
    public void Constructor_DefaultsToZeroSequence()
    {
        var history = CreateHistory();

        Assert.That(
            history.LastSequenceNumber,
            Is.Zero);
    }

    [Test]
    public void Append_AcceptsFirstEvent()
    {
        var history = CreateHistory();

        var gameplayEvent = CreateEvent();

        Assert.DoesNotThrow(() =>
            history.Append(gameplayEvent));

        Assert.That(history.Count, Is.EqualTo(1));
        Assert.That(history.HasEvents, Is.True);
    }

    [Test]
    public void Append_PreservesOriginalEventReference()
    {
        var history = CreateHistory();

        var gameplayEvent = CreateEvent();

        history.Append(gameplayEvent);

        Assert.That(
            history.Events[0],
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void Append_UpdatesFirstEvent()
    {
        var history = CreateHistory();

        var gameplayEvent = CreateEvent();

        history.Append(gameplayEvent);

        Assert.That(
            history.FirstEvent,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void Append_UpdatesLastEvent()
    {
        var history = CreateHistory();

        var gameplayEvent = CreateEvent();

        history.Append(gameplayEvent);

        Assert.That(
            history.LastEvent,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void Append_UpdatesLastSequenceNumber()
    {
        var history = CreateHistory();

        history.Append(CreateEvent());

        Assert.That(
            history.LastSequenceNumber,
            Is.EqualTo(1L));
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(100)]
    [TestCase(1000)]
    public void Append_AcceptsConsecutiveEvents(
        int count)
    {
        var history = CreateHistory();

        for (int i = 1; i <= count; i++)
        {
            history.Append(CreateEvent(i));

            Assert.That(
                history.Count,
                Is.EqualTo(i));

            Assert.That(
                history.LastSequenceNumber,
                Is.EqualTo((long)i));
        }

        Assert.That(
            history.Events.Count,
            Is.EqualTo(count));
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(100)]
    public void Events_PreserveChronologicalOrder(
        int count)
    {
        var history = CreateHistory();

        for (int i = 1; i <= count; i++)
            history.Append(CreateEvent(i));

        for (int i = 0; i < count; i++)
        {
            Assert.That(
                history.Events[i].SequenceNumber,
                Is.EqualTo((long)i + 1));
        }
    }

    [Test]
    public void LaterAppend_PreservesFirstEvent()
    {
        var history = CreateHistory();

        var first = CreateEvent(1);

        history.Append(first);
        history.Append(CreateEvent(2));
        history.Append(CreateEvent(3));

        Assert.That(
            history.FirstEvent,
            Is.SameAs(first));
    }

    [Test]
    public void LaterAppend_ReplacesLastEvent()
    {
        var history = CreateHistory();

        var first = CreateEvent(1);
        var second = CreateEvent(2);

        history.Append(first);
        history.Append(second);

        Assert.That(
            history.LastEvent,
            Is.SameAs(second));

        Assert.That(
            history.LastEvent,
            Is.Not.SameAs(first));
    }

    [Test]
    public void Append_RejectsNullEvent()
    {
        var history = CreateHistory();

        var exception =
            Assert.Throws<ArgumentNullException>(() =>
                history.Append(null));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("gameplayEvent"));

        AssertEmptyHistory(history);
    }

    [Test]
    public void Append_RejectsForeignMatchEvent()
    {
        var history = CreateHistory();

        var gameplayEvent = CreateEvent(
            matchId: OtherMatchId);

        var exception =
            Assert.Throws<ArgumentException>(() =>
                history.Append(gameplayEvent));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("gameplayEvent"));

        AssertEmptyHistory(history);
    }

    [TestCase(2L)]
    [TestCase(10L)]
    [TestCase(long.MaxValue)]
    public void Append_RejectsInvalidFirstSequence(
        long sequenceNumber)
    {
        var history = CreateHistory();

        Assert.Throws<InvalidOperationException>(() =>
            history.Append(
                CreateEvent(sequenceNumber)));

        AssertEmptyHistory(history);
    }

    [Test]
    public void Append_RejectsDuplicateEventReference()
    {
        var history = CreateHistory();

        var gameplayEvent = CreateEvent();

        history.Append(gameplayEvent);

        Assert.Throws<InvalidOperationException>(() =>
            history.Append(gameplayEvent));

        Assert.That(history.Count, Is.EqualTo(1));

        Assert.That(
            history.LastEvent,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void Append_RejectsDuplicateSequenceIdentity()
    {
        var history = CreateHistory();

        var first = CreateEvent(1);
        var duplicate = CreateEvent(1);

        history.Append(first);

        Assert.That(
            duplicate,
            Is.Not.SameAs(first));

        Assert.Throws<InvalidOperationException>(() =>
            history.Append(duplicate));

        Assert.That(history.Count, Is.EqualTo(1));
    }

    [TestCase(1L)]
    [TestCase(2L)]
    [TestCase(3L)]
    public void Append_RejectsPreviouslyRecordedSequence(
        long sequenceNumber)
    {
        var history = CreateHistory();

        history.Append(CreateEvent(1));
        history.Append(CreateEvent(2));
        history.Append(CreateEvent(3));

        Assert.Throws<InvalidOperationException>(() =>
            history.Append(
                CreateEvent(sequenceNumber)));

        Assert.That(history.Count, Is.EqualTo(3));

        Assert.That(
            history.LastSequenceNumber,
            Is.EqualTo(3L));
    }

    [TestCase(3L)]
    [TestCase(10L)]
    [TestCase(long.MaxValue)]
    public void Append_RejectsSequenceGap(
        long sequenceNumber)
    {
        var history = CreateHistory();

        history.Append(CreateEvent(1));

        Assert.Throws<InvalidOperationException>(() =>
            history.Append(
                CreateEvent(sequenceNumber)));

        Assert.That(history.Count, Is.EqualTo(1));

        Assert.That(
            history.LastSequenceNumber,
            Is.EqualTo(1L));
    }

    [Test]
    public void RejectedAppend_PreservesExistingHistory()
    {
        var history = CreateHistory();

        var first = CreateEvent(1);
        var second = CreateEvent(2);

        history.Append(first);
        history.Append(second);

        Assert.Throws<InvalidOperationException>(() =>
            history.Append(CreateEvent(4)));

        Assert.That(history.Count, Is.EqualTo(2));

        Assert.That(
            history.FirstEvent,
            Is.SameAs(first));

        Assert.That(
            history.LastEvent,
            Is.SameAs(second));

        Assert.That(
            history.LastSequenceNumber,
            Is.EqualTo(2L));
    }

    [Test]
    public void RejectedAppend_AllowsCorrectNextSequence()
    {
        var history = CreateHistory();

        history.Append(CreateEvent(1));

        Assert.Throws<InvalidOperationException>(() =>
            history.Append(CreateEvent(3)));

        var second = CreateEvent(2);

        Assert.DoesNotThrow(() =>
            history.Append(second));

        Assert.That(history.Count, Is.EqualTo(2));

        Assert.That(
            history.LastEvent,
            Is.SameAs(second));
    }

    [Test]
    public void ForeignMatchRejection_PreservesHistory()
    {
        var history = CreateHistory();

        var first = CreateEvent(1);

        history.Append(first);

        Assert.Throws<ArgumentException>(() =>
            history.Append(
                CreateEvent(
                    2,
                    matchId: OtherMatchId)));

        Assert.That(history.Count, Is.EqualTo(1));

        Assert.That(
            history.LastEvent,
            Is.SameAs(first));

        Assert.That(
            history.LastSequenceNumber,
            Is.EqualTo(1L));
    }

    [Test]
    public void NullEventRejection_PreservesHistory()
    {
        var history = CreateHistory();

        var first = CreateEvent(1);

        history.Append(first);

        Assert.Throws<ArgumentNullException>(() =>
            history.Append(null));

        Assert.That(history.Count, Is.EqualTo(1));

        Assert.That(
            history.LastEvent,
            Is.SameAs(first));
    }

    [Test]
    public void RepeatedRejections_DoNotModifyHistory()
    {
        var history = CreateHistory();

        history.Append(CreateEvent(1));

        for (int i = 0; i < 10; i++)
        {
            Assert.Throws<InvalidOperationException>(() =>
                history.Append(CreateEvent(3)));
        }

        Assert.That(history.Count, Is.EqualTo(1));

        history.Append(CreateEvent(2));

        Assert.That(history.Count, Is.EqualTo(2));
    }

    [Test]
    public void Events_ExposesReadOnlyCollection()
    {
        var history = CreateHistory();

        history.Append(CreateEvent());

        var collection =
            (IList<GameplayEvent>)history.Events;

        Assert.That(
            collection.IsReadOnly,
            Is.True);
    }

    [Test]
    public void Events_RejectsExternalAddition()
    {
        var history = CreateHistory();

        var collection =
            (IList<GameplayEvent>)history.Events;

        Assert.Throws<NotSupportedException>(() =>
            collection.Add(CreateEvent()));

        AssertEmptyHistory(history);
    }

    [Test]
    public void Events_RejectsExternalRemoval()
    {
        var history = CreateHistory();

        var gameplayEvent = CreateEvent();

        history.Append(gameplayEvent);

        var collection =
            (IList<GameplayEvent>)history.Events;

        Assert.Throws<NotSupportedException>(() =>
            collection.Remove(gameplayEvent));

        Assert.That(history.Count, Is.EqualTo(1));
    }

    [Test]
    public void Events_RejectsExternalIndexedRemoval()
    {
        var history = CreateHistory();

        history.Append(CreateEvent());

        var collection =
            (IList<GameplayEvent>)history.Events;

        Assert.Throws<NotSupportedException>(() =>
            collection.RemoveAt(0));

        Assert.That(history.Count, Is.EqualTo(1));
    }

    [Test]
    public void Events_RejectsExternalReplacement()
    {
        var history = CreateHistory();

        var first = CreateEvent();

        history.Append(first);

        var collection =
            (IList<GameplayEvent>)history.Events;

        Assert.Throws<NotSupportedException>(() =>
            collection[0] = CreateEvent());

        Assert.That(
            history.FirstEvent,
            Is.SameAs(first));
    }

    [Test]
    public void Events_RejectsExternalInsertion()
    {
        var history = CreateHistory();

        history.Append(CreateEvent());

        var collection =
            (IList<GameplayEvent>)history.Events;

        Assert.Throws<NotSupportedException>(() =>
            collection.Insert(0, CreateEvent()));

        Assert.That(history.Count, Is.EqualTo(1));
    }

    [Test]
    public void Events_RejectsExternalClear()
    {
        var history = CreateHistory();

        history.Append(CreateEvent());

        var collection =
            (IList<GameplayEvent>)history.Events;

        Assert.Throws<NotSupportedException>(() =>
            collection.Clear());

        Assert.That(history.Count, Is.EqualTo(1));
    }

    [Test]
    public void Events_ReflectsSubsequentAppends()
    {
        var history = CreateHistory();

        var view = history.Events;

        Assert.That(view.Count, Is.Zero);

        history.Append(CreateEvent(1));

        Assert.That(view.Count, Is.EqualTo(1));

        history.Append(CreateEvent(2));

        Assert.That(view.Count, Is.EqualTo(2));
    }

    [Test]
    public void Events_ReusesReadOnlyView()
    {
        var history = CreateHistory();

        var first = history.Events;

        history.Append(CreateEvent());

        var second = history.Events;

        Assert.That(
            second,
            Is.SameAs(first));
    }

    [Test]
    public void Append_PreservesEventPayload()
    {
        var history = CreateHistory();

        var payload =
            new CardGameplayEventPayload("CardA", 42);

        var gameplayEvent = CreateEvent(
            eventType: GameplayEventType.CardDrawn,
            sourcePlayerIndex: 0,
            payload: payload);

        history.Append(gameplayEvent);

        Assert.That(
            history.LastEvent.Payload,
            Is.SameAs(payload));

        Assert.That(
            history.LastEvent
                .GetPayload<CardGameplayEventPayload>()
                .CardInstanceId,
            Is.EqualTo(42L));
    }

    [Test]
    public void Append_SupportsMixedEventTypes()
    {
        var history = CreateHistory();

        history.Append(CreateEvent(
            1,
            eventType: GameplayEventType.MatchStarted,
            turnNumber: 0,
            roundNumber: 0,
            payload: new MatchStartedGameplayEventPayload(
                12345,
                "PvE",
                0,
                "FighterA",
                "FighterB")));

        history.Append(CreateEvent(
            2,
            eventType: GameplayEventType.TurnStarted));

        history.Append(CreateEvent(
            3,
            eventType: GameplayEventType.CardDrawn,
            sourcePlayerIndex: 0,
            payload: new CardGameplayEventPayload(
                "CardA", 1)));

        history.Append(CreateEvent(
            4,
            eventType: GameplayEventType.EnergyGained,
            sourcePlayerIndex: 0,
            payload: new ResourceGameplayEventPayload(
                0, 2)));

        Assert.That(history.Count, Is.EqualTo(4));

        Assert.That(
            history.Events[0].EventType,
            Is.EqualTo(GameplayEventType.MatchStarted));

        Assert.That(
            history.Events[1].EventType,
            Is.EqualTo(GameplayEventType.TurnStarted));

        Assert.That(
            history.Events[2].EventType,
            Is.EqualTo(GameplayEventType.CardDrawn));

        Assert.That(
            history.Events[3].EventType,
            Is.EqualTo(GameplayEventType.EnergyGained));
    }

    [Test]
    public void Append_PreservesParticipantAttribution()
    {
        var history = CreateHistory();

        var gameplayEvent = CreateEvent(
            sourcePlayerIndex: 0,
            targetPlayerIndex: 1);

        history.Append(gameplayEvent);

        Assert.That(
            history.LastEvent.SourcePlayerIndex,
            Is.EqualTo(0));

        Assert.That(
            history.LastEvent.TargetPlayerIndex,
            Is.EqualTo(1));
    }

    [Test]
    public void Append_PreservesTurnAndRoundInformation()
    {
        var history = CreateHistory();

        var gameplayEvent = CreateEvent(
            turnNumber: 7,
            roundNumber: 4);

        history.Append(gameplayEvent);

        Assert.That(
            history.LastEvent.TurnNumber,
            Is.EqualTo(7));

        Assert.That(
            history.LastEvent.RoundNumber,
            Is.EqualTo(4));
    }

    [Test]
    public void SeparateHistories_MaintainIndependentState()
    {
        var first = new MatchHistory(MatchId);

        var second = new MatchHistory(OtherMatchId);

        first.Append(CreateEvent(1));
        first.Append(CreateEvent(2));

        AssertEmptyHistory(second);

        second.Append(CreateEvent(
            1,
            matchId: OtherMatchId));

        Assert.That(first.Count, Is.EqualTo(2));
        Assert.That(second.Count, Is.EqualTo(1));

        Assert.That(
            first.LastSequenceNumber,
            Is.EqualTo(2L));

        Assert.That(
            second.LastSequenceNumber,
            Is.EqualTo(1L));
    }

    [Test]
    public void SeparateHistories_RejectCrossMatchEvents()
    {
        var first = new MatchHistory(MatchId);

        var second = new MatchHistory(OtherMatchId);

        var gameplayEvent = CreateEvent();

        first.Append(gameplayEvent);

        Assert.Throws<ArgumentException>(() =>
            second.Append(gameplayEvent));

        Assert.That(first.Count, Is.EqualTo(1));

        AssertEmptyHistory(second);
    }

    [Test]
    public void Append_SupportsEventsFromFactory()
    {
        var history = CreateHistory();

        var factory =
            new GameplayEventFactory(MatchId);

        for (int i = 0; i < 10; i++)
        {
            var gameplayEvent = factory.Create(
                GameplayEventType.TurnStarted,
                i + 1,
                i + 1);

            history.Append(gameplayEvent);
        }

        Assert.That(history.Count, Is.EqualTo(10));

        Assert.That(
            history.LastSequenceNumber,
            Is.EqualTo(factory.LastSequenceNumber));
    }

    [Test]
    public void Append_SupportsEventsFromDispatcher()
    {
        var history = CreateHistory();

        var dispatcher =
            new GameEventDispatcher(MatchId);

        for (int i = 0; i < 10; i++)
        {
            var gameplayEvent = dispatcher.Publish(
                GameplayEventType.TurnStarted,
                i + 1,
                i + 1);

            history.Append(gameplayEvent);
        }

        Assert.That(history.Count, Is.EqualTo(10));

        Assert.That(
            history.LastSequenceNumber,
            Is.EqualTo(
                dispatcher.LastPublishedSequenceNumber));

        Assert.That(
            history.LastEvent,
            Is.SameAs(dispatcher.LastPublishedEvent));
    }

    private static void AssertEmptyHistory(
        MatchHistory history)
    {
        Assert.That(history.Count, Is.Zero);
        Assert.That(history.HasEvents, Is.False);
        Assert.That(history.Events.Count, Is.Zero);
        Assert.That(history.FirstEvent, Is.Null);
        Assert.That(history.LastEvent, Is.Null);
        Assert.That(history.LastSequenceNumber, Is.Zero);
    }
}