using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchHistorySnapshotTests
{
    private static readonly Guid MatchId =
        new Guid("12345678-1234-1234-1234-123456789012");

    private static readonly Guid OtherMatchId =
        new Guid("87654321-4321-4321-4321-210987654321");

    private static GameplayEvent CreateEvent(
        long sequence,
        Guid? matchId = null)
    {
        return new GameplayEvent(
            matchId ?? MatchId,
            sequence,
            GameplayEventType.TurnStarted,
            1,
            1);
    }

    [Test]
    public void Constructor_PreservesMatchIdentity()
    {
        var snapshot = new MatchHistorySnapshot(
            MatchId,
            Array.Empty<GameplayEvent>());

        Assert.That(snapshot.MatchId, Is.EqualTo(MatchId));
    }

    [Test]
    public void Constructor_RejectsEmptyMatchIdentity()
    {
        Assert.Throws<ArgumentException>(() =>
            new MatchHistorySnapshot(
                Guid.Empty,
                Array.Empty<GameplayEvent>()));
    }

    [Test]
    public void Constructor_RejectsNullSource()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new MatchHistorySnapshot(MatchId, null));
    }

    [Test]
    public void Constructor_RejectsNullEntry()
    {
        Assert.Throws<ArgumentException>(() =>
            new MatchHistorySnapshot(
                MatchId,
                new GameplayEvent[] { null }));
    }

    [Test]
    public void Constructor_RejectsForeignMatchEvent()
    {
        Assert.Throws<ArgumentException>(() =>
            new MatchHistorySnapshot(
                MatchId,
                new[] { CreateEvent(1, OtherMatchId) }));
    }

    [Test]
    public void Constructor_SupportsEmptySnapshot()
    {
        var snapshot = new MatchHistorySnapshot(
            MatchId,
            Array.Empty<GameplayEvent>());

        Assert.That(snapshot.Count, Is.Zero);
        Assert.That(snapshot.HasEvents, Is.False);
        Assert.That(snapshot.FirstEvent, Is.Null);
        Assert.That(snapshot.LastEvent, Is.Null);
        Assert.That(snapshot.LastSequenceNumber, Is.Zero);
        Assert.That(snapshot.Events, Is.Not.Null);
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(100)]
    [TestCase(1000)]
    public void Constructor_AcceptsConsecutiveEvents(
        int count)
    {
        var events = new List<GameplayEvent>();

        for (int i = 1; i <= count; i++)
            events.Add(CreateEvent(i));

        var snapshot =
            new MatchHistorySnapshot(MatchId, events);

        Assert.That(snapshot.Count, Is.EqualTo(count));
        Assert.That(snapshot.HasEvents, Is.True);

        Assert.That(
            snapshot.LastSequenceNumber,
            Is.EqualTo((long)count));
    }

    [TestCase(2L)]
    [TestCase(10L)]
    [TestCase(long.MaxValue)]
    public void Constructor_RejectsInvalidFirstSequence(
        long sequence)
    {
        Assert.Throws<ArgumentException>(() =>
            new MatchHistorySnapshot(
                MatchId,
                new[] { CreateEvent(sequence) }));
    }

    [TestCase(1L)]
    [TestCase(3L)]
    [TestCase(10L)]
    public void Constructor_RejectsInvalidSecondSequence(
        long sequence)
    {
        Assert.Throws<ArgumentException>(() =>
            new MatchHistorySnapshot(
                MatchId,
                new[]
                {
                    CreateEvent(1),
                    CreateEvent(sequence)
                }));
    }

    [Test]
    public void Constructor_RejectsOutOfOrderEvents()
    {
        Assert.Throws<ArgumentException>(() =>
            new MatchHistorySnapshot(
                MatchId,
                new[]
                {
                    CreateEvent(1),
                    CreateEvent(3),
                    CreateEvent(2)
                }));
    }

    [Test]
    public void Constructor_PreservesEventReferences()
    {
        var first = CreateEvent(1);
        var second = CreateEvent(2);

        var snapshot = new MatchHistorySnapshot(
            MatchId,
            new[] { first, second });

        Assert.That(snapshot.Events[0], Is.SameAs(first));
        Assert.That(snapshot.Events[1], Is.SameAs(second));
    }

    [Test]
    public void Constructor_PreservesChronologicalOrder()
    {
        var snapshot = new MatchHistorySnapshot(
            MatchId,
            new[]
            {
                CreateEvent(1),
                CreateEvent(2),
                CreateEvent(3)
            });

        for (int i = 0; i < snapshot.Count; i++)
        {
            Assert.That(
                snapshot.Events[i].SequenceNumber,
                Is.EqualTo((long)i + 1));
        }
    }

    [Test]
    public void FirstAndLastEvent_ReturnCorrectReferences()
    {
        var first = CreateEvent(1);
        var last = CreateEvent(2);

        var snapshot = new MatchHistorySnapshot(
            MatchId,
            new[] { first, last });

        Assert.That(snapshot.FirstEvent, Is.SameAs(first));
        Assert.That(snapshot.LastEvent, Is.SameAs(last));
    }

    [Test]
    public void Constructor_DefensivelyCopiesSource()
    {
        var source = new List<GameplayEvent>
        {
            CreateEvent(1)
        };

        var snapshot =
            new MatchHistorySnapshot(MatchId, source);

        source.Add(CreateEvent(2));
        source.Clear();

        Assert.That(snapshot.Count, Is.EqualTo(1));
    }

    [Test]
    public void Constructor_DefensivelyCopiesArray()
    {
        var first = CreateEvent(1);

        var source = new[] { first };

        var snapshot =
            new MatchHistorySnapshot(MatchId, source);

        source[0] = CreateEvent(1);

        Assert.That(snapshot.FirstEvent, Is.SameAs(first));
    }

    [Test]
    public void Events_IsReadOnly()
    {
        var snapshot = new MatchHistorySnapshot(
            MatchId,
            new[] { CreateEvent(1) });

        var list =
            (IList<GameplayEvent>)snapshot.Events;

        Assert.That(list.IsReadOnly, Is.True);
    }

    [Test]
    public void Events_RejectsExternalAddition()
    {
        var snapshot = new MatchHistorySnapshot(
            MatchId,
            new[] { CreateEvent(1) });

        var list =
            (IList<GameplayEvent>)snapshot.Events;

        Assert.Throws<NotSupportedException>(() =>
            list.Add(CreateEvent(2)));
    }

    [Test]
    public void Events_RejectsExternalRemoval()
    {
        var snapshot = new MatchHistorySnapshot(
            MatchId,
            new[] { CreateEvent(1) });

        var list =
            (IList<GameplayEvent>)snapshot.Events;

        Assert.Throws<NotSupportedException>(() =>
            list.RemoveAt(0));
    }

    [Test]
    public void Events_RejectsExternalReplacement()
    {
        var snapshot = new MatchHistorySnapshot(
            MatchId,
            new[] { CreateEvent(1) });

        var list =
            (IList<GameplayEvent>)snapshot.Events;

        Assert.Throws<NotSupportedException>(() =>
            list[0] = CreateEvent(1));
    }

    [Test]
    public void Events_RejectsExternalClear()
    {
        var snapshot = new MatchHistorySnapshot(
            MatchId,
            new[] { CreateEvent(1) });

        var list =
            (IList<GameplayEvent>)snapshot.Events;

        Assert.Throws<NotSupportedException>(() =>
            list.Clear());
    }

    [Test]
    public void CreateSnapshot_SupportsEmptyHistory()
    {
        var history = new MatchHistory(MatchId);

        var snapshot = history.CreateSnapshot();

        Assert.That(snapshot.Count, Is.Zero);
        Assert.That(snapshot.MatchId, Is.EqualTo(MatchId));
    }

    [Test]
    public void CreateSnapshot_PreservesRecordedEvents()
    {
        var history = new MatchHistory(MatchId);

        var first = CreateEvent(1);

        history.Append(first);

        var snapshot = history.CreateSnapshot();

        Assert.That(snapshot.Count, Is.EqualTo(1));
        Assert.That(snapshot.FirstEvent, Is.SameAs(first));
    }

    [Test]
    public void Snapshot_IsUnaffectedByLaterAppend()
    {
        var history = new MatchHistory(MatchId);

        history.Append(CreateEvent(1));

        var snapshot = history.CreateSnapshot();

        history.Append(CreateEvent(2));

        Assert.That(history.Count, Is.EqualTo(2));
        Assert.That(snapshot.Count, Is.EqualTo(1));

        Assert.That(
            snapshot.LastSequenceNumber,
            Is.EqualTo(1L));
    }

    [Test]
    public void EmptySnapshot_RemainsEmptyAfterAppend()
    {
        var history = new MatchHistory(MatchId);

        var snapshot = history.CreateSnapshot();

        history.Append(CreateEvent(1));

        Assert.That(snapshot.Count, Is.Zero);
        Assert.That(history.Count, Is.EqualTo(1));
    }

    [Test]
    public void MultipleSnapshots_RetainIndependentBoundaries()
    {
        var history = new MatchHistory(MatchId);

        history.Append(CreateEvent(1));

        var first = history.CreateSnapshot();

        history.Append(CreateEvent(2));

        var second = history.CreateSnapshot();

        history.Append(CreateEvent(3));

        var third = history.CreateSnapshot();

        Assert.That(first.Count, Is.EqualTo(1));
        Assert.That(second.Count, Is.EqualTo(2));
        Assert.That(third.Count, Is.EqualTo(3));
    }

    [Test]
    public void CreateSnapshot_DoesNotModifyHistory()
    {
        var history = new MatchHistory(MatchId);

        var gameplayEvent = CreateEvent(1);

        history.Append(gameplayEvent);

        history.CreateSnapshot();
        history.CreateSnapshot();

        Assert.That(history.Count, Is.EqualTo(1));

        Assert.That(
            history.LastEvent,
            Is.SameAs(gameplayEvent));
    }

    [Test]
    public void CreateSnapshot_ReturnsIndependentInstances()
    {
        var history = new MatchHistory(MatchId);

        var first = history.CreateSnapshot();
        var second = history.CreateSnapshot();

        Assert.That(first, Is.Not.SameAs(second));
    }

    [Test]
    public void LiveViewAndSnapshot_HaveDifferentRetention()
    {
        var history = new MatchHistory(MatchId);

        history.Append(CreateEvent(1));

        var liveView = history.Events;
        var snapshot = history.CreateSnapshot();

        history.Append(CreateEvent(2));

        Assert.That(liveView.Count, Is.EqualTo(2));
        Assert.That(snapshot.Events.Count, Is.EqualTo(1));
    }
}