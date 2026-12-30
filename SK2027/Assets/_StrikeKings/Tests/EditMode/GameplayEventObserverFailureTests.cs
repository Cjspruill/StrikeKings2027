using System;
using NUnit.Framework;
using StrikeKings.Core;

public class GameplayEventObserverFailureTests
{
    private sealed class TestObserver
        : IGameplayEventObserver
    {
        public void OnGameplayEvent(
            GameplayEvent gameplayEvent)
        {
        }
    }

    private sealed class BrokenMessageException
        : Exception
    {
        public override string Message =>
            throw new InvalidOperationException();
    }

    private static GameplayEvent CreateEvent()
    {
        return new GameplayEvent(
            new Guid(
                "12345678-1234-1234-1234-123456789012"),
            1,
            GameplayEventType.TurnStarted,
            1,
            1);
    }

    [Test]
    public void Constructor_PreservesEvent()
    {
        var gameplayEvent = CreateEvent();

        var failure =
            new GameplayEventObserverFailure(
                gameplayEvent,
                new TestObserver(),
                new Exception("Test"));

        Assert.That(
            failure.Event,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void Constructor_CapturesObserverType()
    {
        var failure =
            new GameplayEventObserverFailure(
                CreateEvent(),
                new TestObserver(),
                new Exception("Test"));

        Assert.That(
            failure.ObserverType,
            Is.EqualTo(typeof(TestObserver).FullName));
    }

    [Test]
    public void Constructor_CapturesExceptionType()
    {
        var failure =
            new GameplayEventObserverFailure(
                CreateEvent(),
                new TestObserver(),
                new InvalidOperationException("Test"));

        Assert.That(
            failure.ExceptionType,
            Is.EqualTo(
                typeof(InvalidOperationException).FullName));
    }

    [TestCase("Test failure")]
    [TestCase("")]
    [TestCase("Observer unavailable")]
    public void Constructor_CapturesExceptionMessage(
        string message)
    {
        var failure =
            new GameplayEventObserverFailure(
                CreateEvent(),
                new TestObserver(),
                new Exception(message));

        Assert.That(
            failure.ExceptionMessage,
            Is.EqualTo(message));
    }

    [Test]
    public void Constructor_RejectsNullEvent()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new GameplayEventObserverFailure(
                null,
                new TestObserver(),
                new Exception()));
    }

    [Test]
    public void Constructor_RejectsNullObserver()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new GameplayEventObserverFailure(
                CreateEvent(),
                null,
                new Exception()));
    }

    [Test]
    public void Constructor_RejectsNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new GameplayEventObserverFailure(
                CreateEvent(),
                new TestObserver(),
                null));
    }

    [Test]
    public void Constructor_IsolatesBrokenExceptionMessage()
    {
        var failure =
            new GameplayEventObserverFailure(
                CreateEvent(),
                new TestObserver(),
                new BrokenMessageException());

        Assert.That(
            failure.ExceptionMessage,
            Is.EqualTo(
                "Exception message unavailable."));
    }
}