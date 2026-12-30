using System;
using NUnit.Framework;
using StrikeKings.Core;

public class GameEventDispatcherObserverTests
{
    private static readonly Guid MatchId =
        new Guid("12345678-1234-1234-1234-123456789012");

    private static readonly Guid OtherMatchId =
        new Guid("87654321-4321-4321-4321-210987654321");

    private sealed class TestObserver
        : IGameplayEventObserver
    {
        public void OnGameplayEvent(
            GameplayEvent gameplayEvent)
        {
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
    public void Constructor_DefaultsToNoObservers()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(dispatcher.ObserverCount, Is.Zero);
        Assert.That(dispatcher.HasObservers, Is.False);
    }

    [Test]
    public void RegisterObserver_RegistersNewObserver()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        Assert.That(
            dispatcher.RegisterObserver(observer),
            Is.True);

        Assert.That(
            dispatcher.ContainsObserver(observer),
            Is.True);

        Assert.That(dispatcher.ObserverCount, Is.EqualTo(1));
        Assert.That(dispatcher.HasObservers, Is.True);
    }

    [Test]
    public void RegisterObserver_RejectsDuplicateObserver()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        Assert.That(
            dispatcher.RegisterObserver(observer),
            Is.True);

        Assert.That(
            dispatcher.RegisterObserver(observer),
            Is.False);

        Assert.That(dispatcher.ObserverCount, Is.EqualTo(1));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(10)]
    [TestCase(100)]
    public void RegisterObserver_SupportsMultipleObservers(
        int count)
    {
        var dispatcher = CreateDispatcher();

        for (int i = 0; i < count; i++)
        {
            Assert.That(
                dispatcher.RegisterObserver(
                    new TestObserver()),
                Is.True);
        }

        Assert.That(
            dispatcher.ObserverCount,
            Is.EqualTo(count));
    }

    [Test]
    public void RegisterObserver_RejectsNull()
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentNullException>(() =>
            dispatcher.RegisterObserver(null));

        Assert.That(dispatcher.ObserverCount, Is.Zero);
    }

    [Test]
    public void ContainsObserver_ReturnsFalseForUnknownObserver()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.ContainsObserver(
                new TestObserver()),
            Is.False);
    }

    [Test]
    public void ContainsObserver_RejectsNull()
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentNullException>(() =>
            dispatcher.ContainsObserver(null));
    }

    [Test]
    public void UnregisterObserver_RemovesRegisteredObserver()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);

        Assert.That(
            dispatcher.UnregisterObserver(observer),
            Is.True);

        Assert.That(
            dispatcher.ContainsObserver(observer),
            Is.False);

        Assert.That(dispatcher.ObserverCount, Is.Zero);
        Assert.That(dispatcher.HasObservers, Is.False);
    }

    [Test]
    public void UnregisterObserver_ReturnsFalseForUnknownObserver()
    {
        var dispatcher = CreateDispatcher();

        Assert.That(
            dispatcher.UnregisterObserver(
                new TestObserver()),
            Is.False);
    }

    [Test]
    public void UnregisterObserver_RejectsNull()
    {
        var dispatcher = CreateDispatcher();

        Assert.Throws<ArgumentNullException>(() =>
            dispatcher.UnregisterObserver(null));
    }

    [Test]
    public void ClearObservers_RemovesAllObservers()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(new TestObserver());
        dispatcher.RegisterObserver(new TestObserver());

        dispatcher.ClearObservers();

        Assert.That(dispatcher.ObserverCount, Is.Zero);
        Assert.That(dispatcher.HasObservers, Is.False);
    }

    [Test]
    public void ClearObservers_EmptyRegistryIsSafe()
    {
        var dispatcher = CreateDispatcher();

        Assert.DoesNotThrow(() =>
            dispatcher.ClearObservers());

        Assert.That(dispatcher.ObserverCount, Is.Zero);
    }

    [Test]
    public void CreateObserverSnapshot_PreservesOrder()
    {
        var dispatcher = CreateDispatcher();

        var first = new TestObserver();
        var second = new TestObserver();

        dispatcher.RegisterObserver(first);
        dispatcher.RegisterObserver(second);

        var snapshot =
            dispatcher.CreateObserverSnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(2));
        Assert.That(snapshot[0], Is.SameAs(first));
        Assert.That(snapshot[1], Is.SameAs(second));
    }

    [Test]
    public void CreateObserverSnapshot_IsIndependent()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(new TestObserver());

        var snapshot =
            dispatcher.CreateObserverSnapshot();

        dispatcher.ClearObservers();

        Assert.That(snapshot.Count, Is.EqualTo(1));
        Assert.That(dispatcher.ObserverCount, Is.Zero);
    }

    [Test]
    public void RegisterObserver_DoesNotConsumeEventSequence()
    {
        var dispatcher = CreateDispatcher();

        dispatcher.RegisterObserver(new TestObserver());

        Assert.That(dispatcher.PublishedEventCount, Is.Zero);
        Assert.That(
            dispatcher.LastPublishedSequenceNumber,
            Is.Zero);

        var gameplayEvent = Publish(dispatcher);

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(1L));
    }

    [Test]
    public void ObserverChanges_PreservePublishedEventState()
    {
        var dispatcher = CreateDispatcher();

        var previous = Publish(dispatcher);

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);
        dispatcher.UnregisterObserver(observer);
        dispatcher.RegisterObserver(observer);
        dispatcher.ClearObservers();

        Assert.That(
            dispatcher.PublishedEventCount,
            Is.EqualTo(1L));

        Assert.That(
            dispatcher.LastPublishedSequenceNumber,
            Is.EqualTo(1L));

        Assert.That(
            dispatcher.LastPublishedEvent,
            Is.SameAs(previous));
    }

    [Test]
    public void Publish_PreservesObserverRegistration()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);

        Publish(dispatcher);

        Assert.That(dispatcher.ObserverCount, Is.EqualTo(1));

        Assert.That(
            dispatcher.ContainsObserver(observer),
            Is.True);
    }

    [Test]
    public void FailedPublication_PreservesObserverRegistration()
    {
        var dispatcher = CreateDispatcher();

        var observer = new TestObserver();

        dispatcher.RegisterObserver(observer);

        Assert.Throws<ArgumentException>(() =>
            dispatcher.Publish(
                GameplayEventType.CardDrawn,
                1,
                1));

        Assert.That(dispatcher.ObserverCount, Is.EqualTo(1));

        Assert.That(
            dispatcher.ContainsObserver(observer),
            Is.True);

        Assert.That(dispatcher.PublishedEventCount, Is.Zero);
    }

    [Test]
    public void SeparateDispatchers_MaintainIndependentObservers()
    {
        var first =
            new GameEventDispatcher(MatchId);

        var second =
            new GameEventDispatcher(OtherMatchId);

        var observer = new TestObserver();

        first.RegisterObserver(observer);

        Assert.That(first.ObserverCount, Is.EqualTo(1));
        Assert.That(second.ObserverCount, Is.Zero);

        Assert.That(
            second.ContainsObserver(observer),
            Is.False);
    }

    [Test]
    public void SameObserver_CanRegisterWithSeparateDispatchers()
    {
        var first =
            new GameEventDispatcher(MatchId);

        var second =
            new GameEventDispatcher(OtherMatchId);

        var observer = new TestObserver();

        Assert.That(
            first.RegisterObserver(observer),
            Is.True);

        Assert.That(
            second.RegisterObserver(observer),
            Is.True);

        first.UnregisterObserver(observer);

        Assert.That(
            first.ContainsObserver(observer),
            Is.False);

        Assert.That(
            second.ContainsObserver(observer),
            Is.True);
    }
}