using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class GameEventDispatcherNotificationTests
{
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

    private sealed class BrokenMessageException
        : Exception
    {
        public override string Message =>
            throw new InvalidOperationException();
    }

    private static GameEventDispatcher CreateDispatcher()
    {
        return new GameEventDispatcher(
            new Guid(
                "12345678-1234-1234-1234-123456789012"));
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
    public void Constructor_DefaultsToNoNotificationResult()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.LastNotificationResult,
            Is.Null);

        Assert.That(
            dispatcher.IsNotifyingObservers,
            Is.False);
    }

    [Test]
    public void Publish_ProducesResultWithoutObservers()
    {
        var dispatcher = CreateDispatcher();

        var gameplayEvent = Publish(dispatcher);

        var result = dispatcher.LastNotificationResult;

        Assert.That(result, Is.Not.Null);
        Assert.That(result.Event, Is.SameAs(gameplayEvent));
        Assert.That(result.AttemptedObserverCount, Is.Zero);
        Assert.That(result.SuccessfulObserverCount, Is.Zero);
        Assert.That(result.FailedObserverCount, Is.Zero);
    }

    [Test]
    public void Publish_NotifiesRegisteredObserver()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);

        var gameplayEvent = Publish(dispatcher);

        Assert.That(
            observer.ReceivedEvents.Count,
            Is.EqualTo(1));

        Assert.That(
            observer.ReceivedEvents[0],
            Is.SameAs(gameplayEvent));
    }

    [TestCase(1)]
    [TestCase(5)]
    [TestCase(100)]
    public void Publish_NotifiesAllRegisteredObservers(
        int count)
    {
        var dispatcher = CreateDispatcher();

        var observers = new List<TestObserver>();

        for (int i = 0; i < count; i++)
        {
            var observer = new TestObserver();

            observers.Add(observer);

            dispatcher.RegisterObserver(observer);
        }

        var gameplayEvent = Publish(dispatcher);

        foreach (var observer in observers)
        {
            Assert.That(
                observer.ReceivedEvents.Count,
                Is.EqualTo(1));

            Assert.That(
                observer.ReceivedEvents[0],
                Is.SameAs(gameplayEvent));
        }

        Assert.That(
            dispatcher.LastNotificationResult
                .SuccessfulObserverCount,
            Is.EqualTo(count));
    }

    [Test]
    public void Publish_NotifiesInRegistrationOrder()
    {
        var dispatcher = CreateDispatcher();

        var order = new List<int>();

        dispatcher.RegisterObserver(
            new TestObserver(e => order.Add(1)));

        dispatcher.RegisterObserver(
            new TestObserver(e => order.Add(2)));

        dispatcher.RegisterObserver(
            new TestObserver(e => order.Add(3)));

        Publish(dispatcher);

        CollectionAssert.AreEqual(
            new[] { 1, 2, 3 },
            order);
    }

    [Test]
    public void DuplicateRegistration_DoesNotDuplicateDelivery()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);
        dispatcher.RegisterObserver(observer);

        Publish(dispatcher);

        Assert.That(
            observer.ReceivedEvents.Count,
            Is.EqualTo(1));
    }

    [Test]
    public void RemovedObserver_DoesNotReceiveEvents()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);
        dispatcher.UnregisterObserver(observer);

        Publish(dispatcher);

        Assert.That(
            observer.ReceivedEvents.Count,
            Is.Zero);
    }

    [Test]
    public void ClearedObservers_DoNotReceiveEvents()
    {
        var dispatcher = CreateDispatcher();

        var first = new TestObserver();
        var second = new TestObserver();

        dispatcher.RegisterObserver(first);
        dispatcher.RegisterObserver(second);

        dispatcher.ClearObservers();

        Publish(dispatcher);

        Assert.That(first.ReceivedEvents.Count, Is.Zero);
        Assert.That(second.ReceivedEvents.Count, Is.Zero);
    }

    [Test]
    public void Publish_DeliversEventsInSequenceOrder()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);

        for (int i = 0; i < 10; i++)
            Publish(dispatcher);

        for (int i = 0; i < 10; i++)
        {
            Assert.That(
                observer.ReceivedEvents[i].SequenceNumber,
                Is.EqualTo((long)i + 1));
        }
    }

    [Test]
    public void FailedPublication_DoesNotNotifyObservers()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.CardDrawn,
                1,
                1));

        Assert.That(observer.ReceivedEvents.Count, Is.Zero);

        Assert.That(
            dispatcher.LastNotificationResult,
            Is.Null);
    }

    [Test]
    public void FailedPublication_PreservesPreviousResult()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);

        var previous =
            dispatcher.LastNotificationResult;

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.CardDrawn,
                1,
                1));

        Assert.That(
            dispatcher.LastNotificationResult,
            Is.SameAs(previous));
    }

    [Test]
    public void ObserverException_DoesNotEscapePublication()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                throw new InvalidOperationException(
                    "Observer failed")));

        Assert.DoesNotThrow(() =>
            Publish(dispatcher));
    }

    [Test]
    public void ObserverException_DoesNotPreventLaterDelivery()
    {
        var dispatcher = CreateDispatcher();

        var first = new TestObserver();

        var failing = new TestObserver(e =>
            throw new Exception("Failure"));

        var last = new TestObserver();

        dispatcher.RegisterObserver(first);
        dispatcher.RegisterObserver(failing);
        dispatcher.RegisterObserver(last);

        var gameplayEvent = Publish(dispatcher);

        Assert.That(
            first.ReceivedEvents[0],
            Is.SameAs(gameplayEvent));

        Assert.That(
            last.ReceivedEvents[0],
            Is.SameAs(gameplayEvent));

        var result = dispatcher.LastNotificationResult;

        Assert.That(result.AttemptedObserverCount, Is.EqualTo(3));
        Assert.That(result.SuccessfulObserverCount, Is.EqualTo(2));
        Assert.That(result.FailedObserverCount, Is.EqualTo(1));
    }

    [Test]
    public void ObserverException_PreservesPublishedState()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                throw new Exception("Failure")));

        var gameplayEvent = Publish(dispatcher);

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.SameAs(gameplayEvent));

        Assert.That(
            dispatcher.PublishedEventCount,
            Is.EqualTo(1L));

        Assert.That(
            dispatcher.LastPublishedSequenceNumber,
            Is.EqualTo(1L));
    }

    [Test]
    public void ObserverException_RecordsDiagnosticInformation()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                throw new InvalidOperationException(
                    "Test failure")));

        var gameplayEvent = Publish(dispatcher);

        var failure =
            dispatcher.LastNotificationResult.Failures[0];

        Assert.That(failure.Event, Is.SameAs(gameplayEvent));

        Assert.That(
            failure.ExceptionType,
            Is.EqualTo(
                typeof(InvalidOperationException).FullName));

        Assert.That(
            failure.ExceptionMessage,
            Is.EqualTo("Test failure"));
    }

    [Test]
    public void MultipleFailures_AreRecordedInOrder()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                throw new Exception("First")));

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                throw new Exception("Second")));

        Publish(dispatcher);

        var result = dispatcher.LastNotificationResult;

        Assert.That(result.SuccessfulObserverCount, Is.Zero);
        Assert.That(result.FailedObserverCount, Is.EqualTo(2));

        Assert.That(
            result.Failures[0].ExceptionMessage,
            Is.EqualTo("First"));

        Assert.That(
            result.Failures[1].ExceptionMessage,
            Is.EqualTo("Second"));
    }

    [Test]
    public void BrokenExceptionMessage_DoesNotPreventDelivery()
    {
        var dispatcher = CreateDispatcher();

        var last = new TestObserver();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                throw new BrokenMessageException()));

        dispatcher.RegisterObserver(last);

        Assert.DoesNotThrow(() =>
            Publish(dispatcher));

        Assert.That(
            last.ReceivedEvents.Count,
            Is.EqualTo(1));

        Assert.That(
            dispatcher.LastNotificationResult
                .Failures[0].ExceptionMessage,
            Is.EqualTo("Exception message unavailable."));
    }

    [Test]
    public void ObserverFailure_DoesNotAutomaticallyUnregister()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver(e =>
            throw new Exception("Failure"));

        dispatcher.RegisterObserver(observer);

        Publish(dispatcher);

        Assert.That(
            dispatcher.ContainsObserver(observer),
            Is.True);

        Publish(dispatcher);

        Assert.That(
            observer.ReceivedEvents.Count,
            Is.EqualTo(2));
    }

    [Test]
    public void ObserverFailure_DoesNotCreateSequenceGap()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                throw new Exception("Failure")));

        var first = Publish(dispatcher);
        var second = Publish(dispatcher);

        Assert.That(first.SequenceNumber, Is.EqualTo(1L));
        Assert.That(second.SequenceNumber, Is.EqualTo(2L));
    }

    [Test]
    public void Notification_ExposesActiveNotificationState()
    {
        var dispatcher = CreateDispatcher();

        bool observedState = false;

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                observedState =
                    dispatcher.IsNotifyingObservers));

        Publish(dispatcher);

        Assert.That(observedState, Is.True);

        Assert.That(
            dispatcher.IsNotifyingObservers,
            Is.False);
    }

    [Test]
    public void Notification_ExposesCommittedPublicationState()
    {
        var dispatcher = CreateDispatcher();

        bool committedStateObserved = false;

        dispatcher.RegisterObserver(
            new TestObserver(e =>
            {
                committedStateObserved =
                    ReferenceEquals(
                        dispatcher.LastPublishedEvent, e) &&
                    dispatcher.PublishedEventCount == 1 &&
                    dispatcher.LastPublishedSequenceNumber == 1;
            }));

        Publish(dispatcher);

        Assert.That(committedStateObserved, Is.True);
    }

    [Test]
    public void NotificationState_ResetsAfterObserverFailure()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                throw new Exception("Failure")));

        Publish(dispatcher);

        Assert.That(
            dispatcher.IsNotifyingObservers,
            Is.False);

        Assert.DoesNotThrow(() =>
            Publish(dispatcher));
    }

    [Test]
    public void ReentrantPublication_IsRejected()
    {
        var dispatcher = CreateDispatcher();

        Exception captured = null;

        dispatcher.RegisterObserver(
            new TestObserver(e =>
            {
                try
                {
                    Publish(dispatcher);
                }
                catch (Exception exception)
                {
                    captured = exception;
                }
            }));

        Publish(dispatcher);

        Assert.That(
            captured,
            Is.TypeOf<InvalidOperationException>());

        Assert.That(
            dispatcher.PublishedEventCount,
            Is.EqualTo(1L));
    }

    [Test]
    public void UnhandledReentrantPublication_IsIsolated()
    {
        var dispatcher = CreateDispatcher();

        var last = new TestObserver();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                Publish(dispatcher)));

        dispatcher.RegisterObserver(last);

        Assert.DoesNotThrow(() =>
            Publish(dispatcher));

        Assert.That(
            last.ReceivedEvents.Count,
            Is.EqualTo(1));

        Assert.That(
            dispatcher.LastNotificationResult
                .FailedObserverCount,
            Is.EqualTo(1));

        Assert.That(
            dispatcher.PublishedEventCount,
            Is.EqualTo(1L));
    }

    [Test]
    public void ReentrantPublication_DoesNotConsumeSequence()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver(e =>
            Publish(dispatcher));

        dispatcher.RegisterObserver(observer);

        var first = Publish(dispatcher);

        dispatcher.UnregisterObserver(observer);

        var second = Publish(dispatcher);

        Assert.That(first.SequenceNumber, Is.EqualTo(1L));
        Assert.That(second.SequenceNumber, Is.EqualTo(2L));
    }

    [Test]
    public void ReentrantPublication_PreservesOuterEvent()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                Publish(dispatcher)));

        var gameplayEvent = Publish(dispatcher);

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.SameAs(gameplayEvent));

        Assert.That(
            dispatcher.LastNotificationResult.Event,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void ObserverCanUnregisterItself()
    {
        var dispatcher = CreateDispatcher();

        TestObserver observer = null;

        observer = new TestObserver(e =>
            dispatcher.UnregisterObserver(observer));

        dispatcher.RegisterObserver(observer);

        Publish(dispatcher);
        Publish(dispatcher);

        Assert.That(
            observer.ReceivedEvents.Count,
            Is.EqualTo(1));

        Assert.That(dispatcher.ObserverCount, Is.Zero);
    }

    [Test]
    public void ObserverRemoval_DoesNotChangeCurrentSnapshot()
    {
        var dispatcher = CreateDispatcher();

        var removed = new TestObserver();

        var first = new TestObserver(e =>
            dispatcher.UnregisterObserver(removed));

        dispatcher.RegisterObserver(first);
        dispatcher.RegisterObserver(removed);

        Publish(dispatcher);

        Assert.That(
            removed.ReceivedEvents.Count,
            Is.EqualTo(1));

        Publish(dispatcher);

        Assert.That(
            removed.ReceivedEvents.Count,
            Is.EqualTo(1));
    }

    [Test]
    public void ObserverRegistration_AffectsNextPublication()
    {
        var dispatcher = CreateDispatcher();

        var added = new TestObserver();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                dispatcher.RegisterObserver(added)));

        Publish(dispatcher);

        Assert.That(
            added.ReceivedEvents.Count,
            Is.Zero);

        var second = Publish(dispatcher);

        Assert.That(
            added.ReceivedEvents.Count,
            Is.EqualTo(1));

        Assert.That(
            added.ReceivedEvents[0],
            Is.SameAs(second));
    }

    [Test]
    public void ClearingObservers_DoesNotChangeCurrentSnapshot()
    {
        var dispatcher = CreateDispatcher();

        var last = new TestObserver();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                dispatcher.ClearObservers()));

        dispatcher.RegisterObserver(last);

        Publish(dispatcher);

        Assert.That(
            last.ReceivedEvents.Count,
            Is.EqualTo(1));

        Assert.That(dispatcher.ObserverCount, Is.Zero);

        Publish(dispatcher);

        Assert.That(
            last.ReceivedEvents.Count,
            Is.EqualTo(1));
    }

    [Test]
    public void NotificationResult_UsesOriginalSnapshotCount()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(
            new TestObserver(e =>
                dispatcher.ClearObservers()));

        dispatcher.RegisterObserver(
            new TestObserver());

        Publish(dispatcher);

        Assert.That(dispatcher.ObserverCount, Is.Zero);

        Assert.That(
            dispatcher.LastNotificationResult
                .AttemptedObserverCount,
            Is.EqualTo(2));

        Assert.That(
            dispatcher.LastNotificationResult
                .SuccessfulObserverCount,
            Is.EqualTo(2));
    }

    [Test]
    public void SeparateDispatchers_CanNotifyIndependently()
    {
        var first = CreateDispatcher();

        var second = new GameEventDispatcher(
            new Guid(
                "87654321-4321-4321-4321-210987654321"));

        var secondObserver = new TestObserver();

        second.RegisterObserver(secondObserver);

        first.RegisterObserver(
            new TestObserver(e =>
                Publish(second)));

        Publish(first);

        Assert.That(
            first.PublishedEventCount,
            Is.EqualTo(1L));

        Assert.That(
            second.PublishedEventCount,
            Is.EqualTo(1L));

        Assert.That(
            secondObserver.ReceivedEvents.Count,
            Is.EqualTo(1));
    }

    [Test]
    public void LaterPublication_ReplacesNotificationResult()
    {
        var dispatcher = CreateDispatcher();

        Publish(dispatcher);

        var first =
            dispatcher.LastNotificationResult;

        Publish(dispatcher);

        var second =
            dispatcher.LastNotificationResult;

        Assert.That(second, Is.Not.SameAs(first));

        Assert.That(
            first.Event.SequenceNumber,
            Is.EqualTo(1L));

        Assert.That(
            second.Event.SequenceNumber,
            Is.EqualTo(2L));
    }

    [Test]
    public void LaterSuccess_DoesNotModifyPreviousFailureResult()
    {
        var dispatcher = CreateDispatcher();

        var failing = new TestObserver(e =>
            throw new Exception("Failure"));

        dispatcher.RegisterObserver(failing);

        Publish(dispatcher);

        var first =
            dispatcher.LastNotificationResult;

        dispatcher.UnregisterObserver(failing);

        Publish(dispatcher);

        var second =
            dispatcher.LastNotificationResult;

        Assert.That(first.HasFailures, Is.True);
        Assert.That(first.FailedObserverCount, Is.EqualTo(1));

        Assert.That(second.HasFailures, Is.False);
        Assert.That(second.FailedObserverCount, Is.Zero);
    }
}