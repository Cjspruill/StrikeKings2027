using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class GameEventDispatcherHistoryTests
{
    private static readonly Guid MatchId =
        new Guid("12345678-1234-1234-1234-123456789012");

    private static readonly Guid OtherMatchId =
     new Guid("87654321-4321-4321-4321-210987654321");

    private sealed class TestObserver
        : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> callback;

        public List<GameplayEvent> ReceivedEvents { get; } =
            new List<GameplayEvent>();

        public TestObserver(
            Action<GameplayEvent> callback = null)
        {
            this.callback = callback;
        }

        public void OnGameplayEvent(
            GameplayEvent gameplayEvent)
        {
            ReceivedEvents.Add(gameplayEvent);

            callback?.Invoke(gameplayEvent);
        }
    }

    private static GameEventDispatcher CreateDispatcher()
    {
        return new GameEventDispatcher(MatchId);
    }

    private static GameplayEvent Publish(
        GameEventDispatcher dispatcher)
    {
        return dispatcher.Publish(
            GameplayEventType.TurnStarted,
            1,
            1);
    }

    [Test]
    public void Constructor_CreatesEmptyHistory()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(dispatcher.HistoryCount, Is.Zero);
        Assert.That(dispatcher.HasHistory, Is.False);

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(snapshot.Count, Is.Zero);
        Assert.That(snapshot.HasEvents, Is.False);
    }

    [Test]
    public void Constructor_HistoryPreservesMatchIdentity()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.CreateHistorySnapshot().MatchId,
            Is.EqualTo(MatchId));
    }

    [Test]
    public void Publish_AutomaticallyRecordsEvent()
    {
        var dispatcher = CreateDispatcher();

        var gameplayEvent = Publish(dispatcher);

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(1));

        Assert.That(
            snapshot.FirstEvent,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void Publish_UpdatesHistoryCount()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);

        Assert.That(dispatcher.HistoryCount, Is.EqualTo(1));
        Assert.That(dispatcher.HasHistory, Is.True);
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(100)]
    [TestCase(1000)]
    public void Publish_RecordsEveryEventExactlyOnce(
        int count)
    {
        var dispatcher = CreateDispatcher();

        for (int i = 0; i < count; i++)
            Publish(dispatcher);

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(count));

        for (int i = 0; i < count; i++)
        {
            Assert.That(
                snapshot.Events[i].SequenceNumber,
                Is.EqualTo((long)i + 1));
        }
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(100)]
    public void PublishedEventCount_MatchesHistoryCount(
        int count)
    {
        var dispatcher = CreateDispatcher();

        for (int i = 0; i < count; i++)
            Publish(dispatcher);

        Assert.That(
            dispatcher.PublishedEventCount,
            Is.EqualTo((long)dispatcher.HistoryCount));
    }

    [Test]
    public void LastPublishedEvent_MatchesHistoryLastEvent()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);

        var last = Publish(dispatcher);

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.SameAs(last));

        Assert.That(
            dispatcher.CreateHistorySnapshot().LastEvent,
            Is.SameAs(last));
    }

    [Test]
    public void LastPublishedSequence_MatchesHistorySequence()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);
        Publish(dispatcher);

        Assert.That(
            dispatcher.LastPublishedSequenceNumber,
            Is.EqualTo(
                dispatcher.CreateHistorySnapshot()
                    .LastSequenceNumber));
    }

    [Test]
    public void HasPublishedEvents_MatchesHasHistory()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.HasPublishedEvents,
            Is.EqualTo(dispatcher.HasHistory));

        Publish(dispatcher);

        Assert.That(
            dispatcher.HasPublishedEvents,
            Is.EqualTo(dispatcher.HasHistory));
    }

    [Test]
    public void Publish_WithoutObservers_RecordsHistory()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(dispatcher.ObserverCount, Is.Zero);

        Publish(dispatcher);

        Assert.That(dispatcher.HistoryCount, Is.EqualTo(1));
    }

    [Test]
    public void Publish_WithObservers_RecordsOnlyOneEntry()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(new TestObserver());
        dispatcher.RegisterObserver(new TestObserver());
        dispatcher.RegisterObserver(new TestObserver());

        Publish(dispatcher);

        Assert.That(dispatcher.HistoryCount, Is.EqualTo(1));
    }

    [Test]
    public void ObserverReceivesSameEventAsHistory()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);

        var gameplayEvent = Publish(dispatcher);

        Assert.That(
            observer.ReceivedEvents[0],
            Is.SameAs(gameplayEvent));

        Assert.That(
            dispatcher.CreateHistorySnapshot().FirstEvent,
            Is.SameAs(observer.ReceivedEvents[0]));
    }

    [Test]
    public void History_IsCommittedBeforeObserverNotification()
    {
        var dispatcher = CreateDispatcher();

        bool historyWasCommitted = false;

        dispatcher.RegisterObserver(
            new TestObserver(e =>
            {
                var snapshot =
                    dispatcher.CreateHistorySnapshot();

                historyWasCommitted =
                    snapshot.Count == 1 &&
                    ReferenceEquals(snapshot.LastEvent, e);
            }));

        Publish(dispatcher);

        Assert.That(historyWasCommitted, Is.True);
    }

    [Test]
    public void ObserverSnapshot_ContainsCurrentEvent()
    {
        var dispatcher = CreateDispatcher();

        MatchHistorySnapshot captured = null;

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                captured =
                    dispatcher.CreateHistorySnapshot()));

        var gameplayEvent = Publish(dispatcher);

        Assert.That(captured, Is.Not.Null);

        Assert.That(
            captured.LastEvent,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void ObserverSnapshot_RemainsImmutable()
    {
        var dispatcher = CreateDispatcher();

        MatchHistorySnapshot captured = null;

        var observer = new TestObserver(e =>
            captured = dispatcher.CreateHistorySnapshot());

        dispatcher.RegisterObserver(observer);

        Publish(dispatcher);

        dispatcher.UnregisterObserver(observer);

        Publish(dispatcher);

        Assert.That(captured.Count, Is.EqualTo(1));
        Assert.That(dispatcher.HistoryCount, Is.EqualTo(2));
    }

    [Test]
    public void MultipleObservers_SeeSameCommittedHistory()
    {
        var dispatcher = CreateDispatcher();

        var snapshots = new List<MatchHistorySnapshot>();

        for (int i = 0; i < 3; i++)
        {
            dispatcher.RegisterObserver(
                new TestObserver(e =>
                    snapshots.Add(
                        dispatcher.CreateHistorySnapshot())));
        }

        var gameplayEvent = Publish(dispatcher);

        Assert.That(snapshots.Count, Is.EqualTo(3));

        foreach (var snapshot in snapshots)
        {
            Assert.That(snapshot.Count, Is.EqualTo(1));

            Assert.That(
                snapshot.LastEvent,
                Is.SameAs(gameplayEvent));
        }
    }

    [Test]
    public void InvalidPayload_DoesNotRecordHistory()
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.CardDrawn,
                1,
                1));

        AssertEmptyHistory(dispatcher);
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void InvalidTurn_DoesNotRecordHistory(
        int turnNumber)
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            dispatcher.Publish(
                GameplayEventType.TurnStarted,
                turnNumber,
                1));

        AssertEmptyHistory(dispatcher);
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void InvalidRound_DoesNotRecordHistory(
        int roundNumber)
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            dispatcher.Publish(
                GameplayEventType.TurnStarted,
                1,
                roundNumber));

        AssertEmptyHistory(dispatcher);
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void InvalidSourcePlayer_DoesNotRecordHistory(
        int playerIndex)
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            dispatcher.Publish(
                GameplayEventType.TurnStarted,
                1,
                1,
                sourcePlayerIndex: playerIndex));

        AssertEmptyHistory(dispatcher);
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void InvalidTargetPlayer_DoesNotRecordHistory(
        int playerIndex)
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            dispatcher.Publish(
                GameplayEventType.TurnStarted,
                1,
                1,
                targetPlayerIndex: playerIndex));

        AssertEmptyHistory(dispatcher);
    }

    [TestCase(GameplayEventType.None)]
    [TestCase((GameplayEventType)(-1))]
    [TestCase((GameplayEventType)9999)]
    public void InvalidEventType_DoesNotRecordHistory(
        GameplayEventType eventType)
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            dispatcher.Publish(eventType, 1, 1));

        AssertEmptyHistory(dispatcher);
    }

    [Test]
    public void InvalidPublication_PreservesExistingHistory()
    {
        var dispatcher = CreateDispatcher();

        var first = Publish(dispatcher);

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.CardDrawn,
                1,
                1));

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(1));
        Assert.That(snapshot.LastEvent, Is.SameAs(first));
    }

    [Test]
    public void InvalidPublication_DoesNotCreateHistoryGap()
    {
        var dispatcher = CreateDispatcher();

        var first = Publish(dispatcher);

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.CardDrawn,
                1,
                1));

        var second = Publish(dispatcher);

        Assert.That(first.SequenceNumber, Is.EqualTo(1L));
        Assert.That(second.SequenceNumber, Is.EqualTo(2L));
        Assert.That(dispatcher.HistoryCount, Is.EqualTo(2));
    }

    [Test]
    public void RepeatedInvalidPublications_PreserveHistory()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);

        for (int i = 0; i < 10; i++)
        {
            Assert.Throws<ArgumentException>(() =>
                dispatcher.Publish(
                    GameplayEventType.CardDrawn,
                    1,
                    1));
        }

        Assert.That(dispatcher.HistoryCount, Is.EqualTo(1));

        var second = Publish(dispatcher);

        Assert.That(second.SequenceNumber, Is.EqualTo(2L));
    }

    [Test]
    public void ObserverFailure_DoesNotRemoveHistoryEntry()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                throw new InvalidOperationException(
                    "Observer failure")));

        var gameplayEvent = Publish(dispatcher);

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(1));

        Assert.That(
            snapshot.LastEvent,
            Is.SameAs(gameplayEvent));

        Assert.That(
            dispatcher.LastNotificationResult.HasFailures,
            Is.True);
    }

    [Test]
    public void AllObserversFailing_PreservesHistory()
    {
        var dispatcher = CreateDispatcher();

        for (int i = 0; i < 3; i++)
        {
            dispatcher.RegisterObserver(
                new TestObserver(e =>
                    throw new Exception("Failure")));
        }

        Publish(dispatcher);

        Assert.That(dispatcher.HistoryCount, Is.EqualTo(1));

        Assert.That(
            dispatcher.LastNotificationResult
                .FailedObserverCount,
            Is.EqualTo(3));
    }

    [Test]
    public void RepeatedObserverFailures_PreserveAllEvents()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                throw new Exception("Failure")));

        for (int i = 0; i < 10; i++)
            Publish(dispatcher);

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(10));

        Assert.That(
            snapshot.LastSequenceNumber,
            Is.EqualTo(10L));
    }

    [Test]
    public void ObserverFailure_DoesNotCreateHistoryGap()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver(e =>
            throw new Exception("Failure"));

        dispatcher.RegisterObserver(observer);

        var first = Publish(dispatcher);

        dispatcher.UnregisterObserver(observer);

        var second = Publish(dispatcher);

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(snapshot.Events[0], Is.SameAs(first));
        Assert.That(snapshot.Events[1], Is.SameAs(second));
        Assert.That(second.SequenceNumber, Is.EqualTo(2L));
    }

    [Test]
    public void ReentrantPublication_DoesNotRecordExtraEvent()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                Publish(dispatcher)));

        var gameplayEvent = Publish(dispatcher);

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(1));

        Assert.That(
            snapshot.LastEvent,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void ReentrantPublication_DoesNotCreateHistoryGap()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver(e =>
            Publish(dispatcher));

        dispatcher.RegisterObserver(observer);

        Publish(dispatcher);

        dispatcher.UnregisterObserver(observer);

        var second = Publish(dispatcher);

        Assert.That(dispatcher.HistoryCount, Is.EqualTo(2));
        Assert.That(second.SequenceNumber, Is.EqualTo(2L));
    }

    [Test]
    public void CaughtReentrantPublication_PreservesHistory()
    {
        var dispatcher = CreateDispatcher();

        bool rejected = false;

        dispatcher.RegisterObserver(
            new TestObserver(e =>
            {
                try
                {
                    Publish(dispatcher);
                }
                catch (InvalidOperationException)
                {
                    rejected = true;
                }
            }));

        Publish(dispatcher);

        Assert.That(rejected, Is.True);
        Assert.That(dispatcher.HistoryCount, Is.EqualTo(1));

        Assert.That(
            dispatcher.LastNotificationResult
                .AllObserversSucceeded,
            Is.True);
    }

    [Test]
    public void ClearObservers_DoesNotClearHistory()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(new TestObserver());

        Publish(dispatcher);
        Publish(dispatcher);

        dispatcher.ClearObservers();

        Assert.That(dispatcher.ObserverCount, Is.Zero);
        Assert.That(dispatcher.HistoryCount, Is.EqualTo(2));
    }

    [Test]
    public void ObserverClearingDuringNotification_PreservesHistory()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                dispatcher.ClearObservers()));

        Publish(dispatcher);
        Publish(dispatcher);

        Assert.That(dispatcher.HistoryCount, Is.EqualTo(2));
    }

    [Test]
    public void UnregisterObserver_DoesNotModifyHistory()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);

        var gameplayEvent = Publish(dispatcher);

        dispatcher.UnregisterObserver(observer);

        Assert.That(dispatcher.HistoryCount, Is.EqualTo(1));

        Assert.That(
            dispatcher.CreateHistorySnapshot().LastEvent,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void CreateHistorySnapshot_DoesNotModifyPublication()
    {
        var dispatcher = CreateDispatcher();

        var gameplayEvent = Publish(dispatcher);

        dispatcher.CreateHistorySnapshot();
        dispatcher.CreateHistorySnapshot();

        Assert.That(dispatcher.PublishedEventCount, Is.EqualTo(1L));

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void EarlierSnapshot_DoesNotGrowWithDispatcher()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);

        var earlier =
            dispatcher.CreateHistorySnapshot();

        Publish(dispatcher);
        Publish(dispatcher);

        var later =
            dispatcher.CreateHistorySnapshot();

        Assert.That(earlier.Count, Is.EqualTo(1));
        Assert.That(later.Count, Is.EqualTo(3));
    }

    [Test]
    public void EmptySnapshot_RemainsEmptyAfterPublication()
    {
        var dispatcher = CreateDispatcher();

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Publish(dispatcher);

        Assert.That(snapshot.Count, Is.Zero);
        Assert.That(dispatcher.HistoryCount, Is.EqualTo(1));
    }

    [Test]
    public void SnapshotEvents_CannotModifyDispatcherHistory()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        var list =
            (IList<GameplayEvent>)snapshot.Events;

        Assert.Throws<NotSupportedException>(() =>
            list.Clear());

        Assert.That(dispatcher.HistoryCount, Is.EqualTo(1));
    }

    [Test]
    public void SeparateDispatchers_MaintainIndependentHistories()
    {
        var first = CreateDispatcher();

        var second =
            new GameEventDispatcher(OtherMatchId);

        Publish(first);
        Publish(first);

        Publish(second);

        Assert.That(first.HistoryCount, Is.EqualTo(2));
        Assert.That(second.HistoryCount, Is.EqualTo(1));

        Assert.That(
            first.CreateHistorySnapshot().MatchId,
            Is.EqualTo(MatchId));

        Assert.That(
            second.CreateHistorySnapshot().MatchId,
            Is.EqualTo(OtherMatchId));
    }

    [Test]
    public void SeparateDispatchers_AllocateIndependentSequences()
    {
        var first = CreateDispatcher();

        var second =
            new GameEventDispatcher(OtherMatchId);

        var firstEvent = Publish(first);
        var secondEvent = Publish(second);

        Assert.That(firstEvent.SequenceNumber, Is.EqualTo(1L));
        Assert.That(secondEvent.SequenceNumber, Is.EqualTo(1L));

        Assert.That(
            firstEvent.MatchId,
            Is.Not.EqualTo(secondEvent.MatchId));
    }

    [Test]
    public void CrossDispatcherNotification_PreservesBothHistories()
    {
        var first = CreateDispatcher();

        var second =
            new GameEventDispatcher(OtherMatchId);

        first.RegisterObserver(
            new TestObserver(e =>
                Publish(second)));

        Publish(first);

        Assert.That(first.HistoryCount, Is.EqualTo(1));
        Assert.That(second.HistoryCount, Is.EqualTo(1));
    }

    [Test]
    public void History_PreservesPayloadReference()
    {
        var dispatcher = CreateDispatcher();

        var payload =
            new CardGameplayEventPayload("CardA", 42);

        dispatcher.Publish(
            GameplayEventType.CardDrawn,
            1,
            1,
            sourcePlayerIndex: 0,
            payload: payload);

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(
            snapshot.LastEvent.Payload,
            Is.SameAs(payload));
    }

    [Test]
    public void History_PreservesParticipantAttribution()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.Publish(
            GameplayEventType.CardPlayed,
            1,
            1,
            sourcePlayerIndex: 0,
            targetPlayerIndex: 1,
            payload: new CardGameplayEventPayload(
                "CardA", 42));

        var gameplayEvent =
            dispatcher.CreateHistorySnapshot().LastEvent;

        Assert.That(gameplayEvent.SourcePlayerIndex, Is.EqualTo(0));
        Assert.That(gameplayEvent.TargetPlayerIndex, Is.EqualTo(1));
    }

    [Test]
    public void History_PreservesTurnAndRound()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.Publish(
            GameplayEventType.TurnStarted,
            7,
            4);

        var gameplayEvent =
            dispatcher.CreateHistorySnapshot().LastEvent;

        Assert.That(gameplayEvent.TurnNumber, Is.EqualTo(7));
        Assert.That(gameplayEvent.RoundNumber, Is.EqualTo(4));
    }

    [Test]
    public void History_SupportsMixedEventTypes()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.Publish(
            GameplayEventType.RoundStarted,
            0,
            1);

        dispatcher.Publish(
            GameplayEventType.TurnStarted,
            1,
            1);

        dispatcher.Publish(
            GameplayEventType.CardDrawn,
            1,
            1,
            sourcePlayerIndex: 0,
            payload: new CardGameplayEventPayload(
                "CardA", 1));

        dispatcher.Publish(
            GameplayEventType.EnergyGained,
            1,
            1,
            sourcePlayerIndex: 0,
            payload: new ResourceGameplayEventPayload(
                0, 2));

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(4));

        Assert.That(
            snapshot.Events[0].EventType,
            Is.EqualTo(GameplayEventType.RoundStarted));

        Assert.That(
            snapshot.Events[1].EventType,
            Is.EqualTo(GameplayEventType.TurnStarted));

        Assert.That(
            snapshot.Events[2].EventType,
            Is.EqualTo(GameplayEventType.CardDrawn));

        Assert.That(
            snapshot.Events[3].EventType,
            Is.EqualTo(GameplayEventType.EnergyGained));
    }

    [Test]
    public void HistoryQueries_CanRetrievePublishedEvent()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);

        var second = Publish(dispatcher);

        var snapshot =
            dispatcher.CreateHistorySnapshot();

        Assert.That(
            MatchHistoryQueries.TryGetEvent(
                snapshot,
                2,
                out var retrieved),
            Is.True);

        Assert.That(retrieved, Is.SameAs(second));
    }

    [Test]
    public void HistoryQueries_CanFilterPublishedEvents()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);

        dispatcher.Publish(
            GameplayEventType.CardDrawn,
            1,
            1,
            sourcePlayerIndex: 0,
            payload: new CardGameplayEventPayload(
                "CardA", 1));

        Publish(dispatcher);

        var results =
            MatchHistoryQueries.GetByEventType(
                dispatcher.CreateHistorySnapshot(),
                GameplayEventType.TurnStarted);

        Assert.That(results.Count, Is.EqualTo(2));

        Assert.That(
            results[0].SequenceNumber,
            Is.EqualTo(1L));

        Assert.That(
            results[1].SequenceNumber,
            Is.EqualTo(3L));
    }

    [Test]
    public void NotificationResult_MatchesRecordedHistoryEvent()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);

        Assert.That(
            dispatcher.LastNotificationResult.Event,
            Is.SameAs(
                dispatcher.CreateHistorySnapshot().LastEvent));
    }

    [Test]
    public void History_IsNotExposedAsMutableProperty()
    {
        var properties =
            typeof(GameEventDispatcher).GetProperties(
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);

        foreach (var property in properties)
        {
            Assert.That(
                property.PropertyType,
                Is.Not.EqualTo(typeof(MatchHistory)));
        }
    }

    [Test]
    public void History_IsNotExposedAsMutableMethodResult()
    {
        var methods =
            typeof(GameEventDispatcher).GetMethods(
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);

        foreach (var method in methods)
        {
            Assert.That(
                method.ReturnType,
                Is.Not.EqualTo(typeof(MatchHistory)));
        }
    }

    private static void AssertEmptyHistory(
        GameEventDispatcher dispatcher)
    {
        Assert.That(dispatcher.HistoryCount, Is.Zero);
        Assert.That(dispatcher.HasHistory, Is.False);
        Assert.That(dispatcher.PublishedEventCount, Is.Zero);
        Assert.That(dispatcher.HasPublishedEvents, Is.False);
        Assert.That(dispatcher.LastPublishedEvent, Is.Null);
        Assert.That(dispatcher.LastPublishedSequenceNumber, Is.Zero);
        Assert.That(dispatcher.CreateHistorySnapshot().Count, Is.Zero);
    }
}