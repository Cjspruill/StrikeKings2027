using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class GameplayEventObserverRegistryTests
{
    private sealed class TestObserver
        : IGameplayEventObserver
    {
        public void OnGameplayEvent(
            GameplayEvent gameplayEvent)
        {
        }
    }

    private sealed class EqualObserver
        : IGameplayEventObserver
    {
        public void OnGameplayEvent(
            GameplayEvent gameplayEvent)
        {
        }

        public override bool Equals(object obj)
        {
            return obj is EqualObserver;
        }

        public override int GetHashCode()
        {
            return 1;
        }
    }

    [Test]
    public void Constructor_DefaultsToEmptyRegistry()
    {
        var registry =
            new GameplayEventObserverRegistry();

        Assert.That(registry.Count, Is.Zero);
        Assert.That(registry.HasObservers, Is.False);
    }

    [Test]
    public void Register_AcceptsNewObserver()
    {
        var registry =
            new GameplayEventObserverRegistry();

        Assert.That(
            registry.Register(new TestObserver()),
            Is.True);
    }

    [Test]
    public void Register_IncrementsCount()
    {
        var registry =
            new GameplayEventObserverRegistry();

        registry.Register(new TestObserver());

        Assert.That(registry.Count, Is.EqualTo(1));
        Assert.That(registry.HasObservers, Is.True);
    }

    [Test]
    public void Register_RejectsDuplicateInstance()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var observer = new TestObserver();

        Assert.That(registry.Register(observer), Is.True);
        Assert.That(registry.Register(observer), Is.False);
        Assert.That(registry.Count, Is.EqualTo(1));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(10)]
    [TestCase(100)]
    public void Register_SupportsMultipleObservers(
        int count)
    {
        var registry =
            new GameplayEventObserverRegistry();

        for (int i = 0; i < count; i++)
        {
            Assert.That(
                registry.Register(new TestObserver()),
                Is.True);
        }

        Assert.That(registry.Count, Is.EqualTo(count));
    }

    [Test]
    public void Register_RejectsNullObserver()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var exception =
            Assert.Throws<ArgumentNullException>(() =>
                registry.Register(null));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("observer"));

        Assert.That(registry.Count, Is.Zero);
    }

    [Test]
    public void Register_UsesReferenceIdentity()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var first = new EqualObserver();
        var second = new EqualObserver();

        Assert.That(first.Equals(second), Is.True);

        Assert.That(registry.Register(first), Is.True);
        Assert.That(registry.Register(second), Is.True);

        Assert.That(registry.Count, Is.EqualTo(2));
    }

    [Test]
    public void Contains_ReturnsTrueForRegisteredObserver()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var observer = new TestObserver();

        registry.Register(observer);

        Assert.That(registry.Contains(observer), Is.True);
    }

    [Test]
    public void Contains_ReturnsFalseForUnknownObserver()
    {
        var registry =
            new GameplayEventObserverRegistry();

        Assert.That(
            registry.Contains(new TestObserver()),
            Is.False);
    }

    [Test]
    public void Contains_RejectsNullObserver()
    {
        var registry =
            new GameplayEventObserverRegistry();

        Assert.Throws<ArgumentNullException>(() =>
            registry.Contains(null));
    }

    [Test]
    public void Contains_UsesReferenceIdentity()
    {
        var registry =
            new GameplayEventObserverRegistry();

        registry.Register(new EqualObserver());

        Assert.That(
            registry.Contains(new EqualObserver()),
            Is.False);
    }

    [Test]
    public void Unregister_RemovesRegisteredObserver()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var observer = new TestObserver();

        registry.Register(observer);

        Assert.That(
            registry.Unregister(observer),
            Is.True);

        Assert.That(
            registry.Contains(observer),
            Is.False);
    }

    [Test]
    public void Unregister_ReturnsFalseForUnknownObserver()
    {
        var registry =
            new GameplayEventObserverRegistry();

        Assert.That(
            registry.Unregister(new TestObserver()),
            Is.False);
    }

    [Test]
    public void Unregister_DecrementsCount()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var observer = new TestObserver();

        registry.Register(observer);
        registry.Register(new TestObserver());

        registry.Unregister(observer);

        Assert.That(registry.Count, Is.EqualTo(1));
        Assert.That(registry.HasObservers, Is.True);
    }

    [Test]
    public void Unregister_LastObserverLeavesEmptyRegistry()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var observer = new TestObserver();

        registry.Register(observer);
        registry.Unregister(observer);

        Assert.That(registry.Count, Is.Zero);
        Assert.That(registry.HasObservers, Is.False);
    }

    [Test]
    public void Unregister_RejectsNullObserver()
    {
        var registry =
            new GameplayEventObserverRegistry();

        Assert.Throws<ArgumentNullException>(() =>
            registry.Unregister(null));
    }

    [Test]
    public void Unregister_UsesReferenceIdentity()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var first = new EqualObserver();
        var second = new EqualObserver();

        registry.Register(first);
        registry.Register(second);

        Assert.That(
            registry.Unregister(second),
            Is.True);

        Assert.That(registry.Contains(first), Is.True);
        Assert.That(registry.Contains(second), Is.False);
        Assert.That(registry.Count, Is.EqualTo(1));
    }

    [Test]
    public void Unregister_DoesNotRemoveEqualUnknownObserver()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var observer = new EqualObserver();

        registry.Register(observer);

        Assert.That(
            registry.Unregister(new EqualObserver()),
            Is.False);

        Assert.That(registry.Contains(observer), Is.True);
    }

    [Test]
    public void Unregister_RepeatedRemovalReturnsFalse()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var observer = new TestObserver();

        registry.Register(observer);

        Assert.That(
            registry.Unregister(observer),
            Is.True);

        Assert.That(
            registry.Unregister(observer),
            Is.False);
    }

    [Test]
    public void Register_AllowsPreviouslyRemovedObserver()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var observer = new TestObserver();

        registry.Register(observer);
        registry.Unregister(observer);

        Assert.That(registry.Register(observer), Is.True);
        Assert.That(registry.Contains(observer), Is.True);
        Assert.That(registry.Count, Is.EqualTo(1));
    }

    [Test]
    public void Clear_RemovesAllObservers()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var first = new TestObserver();
        var second = new TestObserver();

        registry.Register(first);
        registry.Register(second);

        registry.Clear();

        Assert.That(registry.Count, Is.Zero);
        Assert.That(registry.HasObservers, Is.False);
        Assert.That(registry.Contains(first), Is.False);
        Assert.That(registry.Contains(second), Is.False);
    }

    [Test]
    public void Clear_EmptyRegistryIsSafe()
    {
        var registry =
            new GameplayEventObserverRegistry();

        Assert.DoesNotThrow(() => registry.Clear());

        Assert.That(registry.Count, Is.Zero);
    }

    [Test]
    public void Clear_AllowsSubsequentRegistration()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var observer = new TestObserver();

        registry.Register(observer);
        registry.Clear();

        Assert.That(registry.Register(observer), Is.True);
    }

    [Test]
    public void CreateSnapshot_ReturnsEmptyCollectionInitially()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var snapshot = registry.CreateSnapshot();

        Assert.That(snapshot, Is.Not.Null);
        Assert.That(snapshot.Count, Is.Zero);
    }

    [Test]
    public void CreateSnapshot_PreservesRegistrationOrder()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var first = new TestObserver();
        var second = new TestObserver();
        var third = new TestObserver();

        registry.Register(first);
        registry.Register(second);
        registry.Register(third);

        var snapshot = registry.CreateSnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(3));
        Assert.That(snapshot[0], Is.SameAs(first));
        Assert.That(snapshot[1], Is.SameAs(second));
        Assert.That(snapshot[2], Is.SameAs(third));
    }

    [Test]
    public void CreateSnapshot_IsReadOnly()
    {
        var registry =
            new GameplayEventObserverRegistry();

        registry.Register(new TestObserver());

        var snapshot = registry.CreateSnapshot();

        var list =
            (IList<IGameplayEventObserver>)snapshot;

        Assert.That(list.IsReadOnly, Is.True);

        Assert.Throws<NotSupportedException>(() =>
            list.Add(new TestObserver()));

        Assert.Throws<NotSupportedException>(() =>
            list.RemoveAt(0));

        Assert.Throws<NotSupportedException>(() =>
            list[0] = new TestObserver());
    }

    [Test]
    public void Snapshot_IsUnaffectedByLaterRegistration()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var first = new TestObserver();

        registry.Register(first);

        var snapshot = registry.CreateSnapshot();

        registry.Register(new TestObserver());

        Assert.That(snapshot.Count, Is.EqualTo(1));
        Assert.That(snapshot[0], Is.SameAs(first));
        Assert.That(registry.Count, Is.EqualTo(2));
    }

    [Test]
    public void Snapshot_IsUnaffectedByLaterRemoval()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var observer = new TestObserver();

        registry.Register(observer);

        var snapshot = registry.CreateSnapshot();

        registry.Unregister(observer);

        Assert.That(snapshot.Count, Is.EqualTo(1));
        Assert.That(snapshot[0], Is.SameAs(observer));
        Assert.That(registry.Count, Is.Zero);
    }

    [Test]
    public void Snapshot_IsUnaffectedByClear()
    {
        var registry =
            new GameplayEventObserverRegistry();

        registry.Register(new TestObserver());
        registry.Register(new TestObserver());

        var snapshot = registry.CreateSnapshot();

        registry.Clear();

        Assert.That(snapshot.Count, Is.EqualTo(2));
        Assert.That(registry.Count, Is.Zero);
    }

    [Test]
    public void NewSnapshot_ReflectsCurrentRegistry()
    {
        var registry =
            new GameplayEventObserverRegistry();

        registry.Register(new TestObserver());

        var first = registry.CreateSnapshot();

        registry.Register(new TestObserver());

        var second = registry.CreateSnapshot();

        Assert.That(first.Count, Is.EqualTo(1));
        Assert.That(second.Count, Is.EqualTo(2));
    }

    [Test]
    public void DuplicateRegistration_DoesNotChangeOrder()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var first = new TestObserver();
        var second = new TestObserver();

        registry.Register(first);
        registry.Register(second);
        registry.Register(first);

        var snapshot = registry.CreateSnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(2));
        Assert.That(snapshot[0], Is.SameAs(first));
        Assert.That(snapshot[1], Is.SameAs(second));
    }

    [Test]
    public void ReregisteredObserver_MovesToEnd()
    {
        var registry =
            new GameplayEventObserverRegistry();

        var first = new TestObserver();
        var second = new TestObserver();

        registry.Register(first);
        registry.Register(second);

        registry.Unregister(first);
        registry.Register(first);

        var snapshot = registry.CreateSnapshot();

        Assert.That(snapshot[0], Is.SameAs(second));
        Assert.That(snapshot[1], Is.SameAs(first));
    }

    [Test]
    public void SeparateRegistries_MaintainIndependentState()
    {
        var first =
            new GameplayEventObserverRegistry();

        var second =
            new GameplayEventObserverRegistry();

        var observer = new TestObserver();

        first.Register(observer);

        Assert.That(first.Contains(observer), Is.True);
        Assert.That(second.Contains(observer), Is.False);

        Assert.That(first.Count, Is.EqualTo(1));
        Assert.That(second.Count, Is.Zero);
    }
}