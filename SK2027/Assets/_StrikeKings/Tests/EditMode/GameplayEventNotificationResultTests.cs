using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class GameplayEventNotificationResultTests
{
    private sealed class TestObserver
        : IGameplayEventObserver
    {
        public void OnGameplayEvent(
            GameplayEvent gameplayEvent)
        {
        }
    }

    private static GameplayEvent CreateEvent(
        long sequence = 1)
    {
        return new GameplayEvent(
            new Guid(
                "12345678-1234-1234-1234-123456789012"),
            sequence,
            GameplayEventType.TurnStarted,
            1,
            1);
    }

    private static GameplayEventObserverFailure
        CreateFailure(GameplayEvent gameplayEvent)
    {
        return new GameplayEventObserverFailure(
            gameplayEvent,
            new TestObserver(),
            new Exception("Test failure"));
    }

    [Test]
    public void Constructor_PreservesEvent()
    {
        var gameplayEvent = CreateEvent();

        var result =
            new GameplayEventNotificationResult(
                gameplayEvent,
                0,
                0,
                Array.Empty<GameplayEventObserverFailure>());

        Assert.That(
            result.Event,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void Constructor_SupportsNoObservers()
    {
        var result =
            new GameplayEventNotificationResult(
                CreateEvent(),
                0,
                0,
                Array.Empty<GameplayEventObserverFailure>());

        Assert.That(result.AttemptedObserverCount, Is.Zero);
        Assert.That(result.SuccessfulObserverCount, Is.Zero);
        Assert.That(result.FailedObserverCount, Is.Zero);
        Assert.That(result.HasFailures, Is.False);
        Assert.That(result.AllObserversSucceeded, Is.True);
    }

    [TestCase(1)]
    [TestCase(5)]
    [TestCase(100)]
    public void Constructor_SupportsAllSuccessfulObservers(
        int count)
    {
        var result =
            new GameplayEventNotificationResult(
                CreateEvent(),
                count,
                count,
                Array.Empty<GameplayEventObserverFailure>());

        Assert.That(
            result.AttemptedObserverCount,
            Is.EqualTo(count));

        Assert.That(
            result.SuccessfulObserverCount,
            Is.EqualTo(count));

        Assert.That(result.FailedObserverCount, Is.Zero);
        Assert.That(result.AllObserversSucceeded, Is.True);
    }

    [TestCase(1, 0)]
    [TestCase(5, 2)]
    [TestCase(10, 9)]
    public void Constructor_SupportsFailedObservers(
        int attempted,
        int successful)
    {
        var gameplayEvent = CreateEvent();

        var failures =
            new List<GameplayEventObserverFailure>();

        for (int i = successful; i < attempted; i++)
            failures.Add(CreateFailure(gameplayEvent));

        var result =
            new GameplayEventNotificationResult(
                gameplayEvent,
                attempted,
                successful,
                failures);

        Assert.That(
            result.FailedObserverCount,
            Is.EqualTo(attempted - successful));

        Assert.That(result.HasFailures, Is.True);
        Assert.That(result.AllObserversSucceeded, Is.False);
    }

    [Test]
    public void Constructor_RejectsNullEvent()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new GameplayEventNotificationResult(
                null,
                0,
                0,
                Array.Empty<GameplayEventObserverFailure>()));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeAttemptedCount(
        int count)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new GameplayEventNotificationResult(
                CreateEvent(),
                count,
                0,
                Array.Empty<GameplayEventObserverFailure>()));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeSuccessfulCount(
        int count)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new GameplayEventNotificationResult(
                CreateEvent(),
                1,
                count,
                Array.Empty<GameplayEventObserverFailure>()));
    }

    [Test]
    public void Constructor_RejectsExcessSuccessfulCount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new GameplayEventNotificationResult(
                CreateEvent(),
                1,
                2,
                Array.Empty<GameplayEventObserverFailure>()));
    }

    [Test]
    public void Constructor_RejectsNullFailureCollection()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new GameplayEventNotificationResult(
                CreateEvent(),
                0,
                0,
                null));
    }

    [Test]
    public void Constructor_RejectsNullFailureEntry()
    {
        Assert.Throws<ArgumentException>(() =>
            new GameplayEventNotificationResult(
                CreateEvent(),
                1,
                0,
                new GameplayEventObserverFailure[]
                {
                    null
                }));
    }

    [Test]
    public void Constructor_RejectsFailureFromDifferentEvent()
    {
        var gameplayEvent = CreateEvent(1);

        var failure =
            CreateFailure(CreateEvent(2));

        Assert.Throws<ArgumentException>(() =>
            new GameplayEventNotificationResult(
                gameplayEvent,
                1,
                0,
                new[] { failure }));
    }

    [Test]
    public void Constructor_RejectsMissingFailureCount()
    {
        Assert.Throws<ArgumentException>(() =>
            new GameplayEventNotificationResult(
                CreateEvent(),
                2,
                1,
                Array.Empty<GameplayEventObserverFailure>()));
    }

    [Test]
    public void Constructor_RejectsExcessFailureCount()
    {
        var gameplayEvent = CreateEvent();

        Assert.Throws<ArgumentException>(() =>
            new GameplayEventNotificationResult(
                gameplayEvent,
                1,
                1,
                new[] { CreateFailure(gameplayEvent) }));
    }

    [Test]
    public void Constructor_DefensivelyCopiesFailures()
    {
        var gameplayEvent = CreateEvent();

        var failures =
            new List<GameplayEventObserverFailure>
            {
                CreateFailure(gameplayEvent)
            };

        var result =
            new GameplayEventNotificationResult(
                gameplayEvent,
                1,
                0,
                failures);

        failures.Clear();

        Assert.That(result.Failures.Count, Is.EqualTo(1));
    }

    [Test]
    public void Failures_IsReadOnly()
    {
        var gameplayEvent = CreateEvent();

        var failure = CreateFailure(gameplayEvent);

        var result =
            new GameplayEventNotificationResult(
                gameplayEvent,
                1,
                0,
                new[] { failure });

        var list =
            (IList<GameplayEventObserverFailure>)
                result.Failures;

        Assert.That(list.IsReadOnly, Is.True);

        Assert.Throws<NotSupportedException>(() =>
            list.Clear());
    }

    [Test]
    public void Constructor_PreservesFailureOrder()
    {
        var gameplayEvent = CreateEvent();

        var first = CreateFailure(gameplayEvent);
        var second = CreateFailure(gameplayEvent);

        var result =
            new GameplayEventNotificationResult(
                gameplayEvent,
                2,
                0,
                new[] { first, second });

        Assert.That(
            result.Failures[0],
            Is.SameAs(first));

        Assert.That(
            result.Failures[1],
            Is.SameAs(second));
    }
}