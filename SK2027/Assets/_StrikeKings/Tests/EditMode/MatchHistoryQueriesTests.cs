using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchHistoryQueriesTests
{
    private static readonly Guid MatchId =
        new Guid("12345678-1234-1234-1234-123456789012");

    private static MatchHistory CreateHistory()
    {
        var history = new MatchHistory(MatchId);

        history.Append(new GameplayEvent(
            MatchId, 1,
            GameplayEventType.RoundStarted,
            0, 1));

        history.Append(new GameplayEvent(
            MatchId, 2,
            GameplayEventType.TurnStarted,
            1, 1, 0));

        history.Append(new GameplayEvent(
            MatchId, 3,
            GameplayEventType.CardDrawn,
            1, 1, 0,
            payload: new CardGameplayEventPayload(
                "CardA", 1)));

        history.Append(new GameplayEvent(
            MatchId, 4,
            GameplayEventType.CardPlayed,
            1, 1, 0, 1,
            new CardGameplayEventPayload("CardA", 1)));

        history.Append(new GameplayEvent(
            MatchId, 5,
            GameplayEventType.TurnCompleted,
            1, 1, 0));

        history.Append(new GameplayEvent(
            MatchId, 6,
            GameplayEventType.TurnStarted,
            2, 1, 1));

        history.Append(new GameplayEvent(
            MatchId, 7,
            GameplayEventType.CardDrawn,
            2, 1, 1,
            payload: new CardGameplayEventPayload(
                "CardB", 2)));

        history.Append(new GameplayEvent(
            MatchId, 8,
            GameplayEventType.CardPlayed,
            2, 1, 1, 1,
            new CardGameplayEventPayload("CardB", 2)));

        history.Append(new GameplayEvent(
            MatchId, 9,
            GameplayEventType.TurnCompleted,
            2, 1, 1));

        history.Append(new GameplayEvent(
            MatchId, 10,
            GameplayEventType.RoundCompleted,
            2, 1));

        history.Append(new GameplayEvent(
            MatchId, 11,
            GameplayEventType.RoundStarted,
            3, 2));

        return history;
    }

    private static MatchHistorySnapshot CreateSnapshot()
    {
        return CreateHistory().CreateSnapshot();
    }

    private static MatchHistorySnapshot CreateEmptySnapshot()
    {
        return new MatchHistory(MatchId).CreateSnapshot();
    }

    [TestCase(1L)]
    [TestCase(5L)]
    [TestCase(11L)]
    public void TryGetEvent_ReturnsCorrectEvent(
        long sequence)
    {
        var snapshot = CreateSnapshot();

        Assert.That(
            MatchHistoryQueries.TryGetEvent(
                snapshot,
                sequence,
                out var gameplayEvent),
            Is.True);

        Assert.That(
            gameplayEvent.SequenceNumber,
            Is.EqualTo(sequence));

        Assert.That(
            gameplayEvent,
            Is.SameAs(snapshot.Events[(int)sequence - 1]));
    }

    [TestCase(12L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue)]
    public void TryGetEvent_ReturnsFalseForMissingEvent(
        long sequence)
    {
        Assert.That(
            MatchHistoryQueries.TryGetEvent(
                CreateSnapshot(),
                sequence,
                out var gameplayEvent),
            Is.False);

        Assert.That(gameplayEvent, Is.Null);
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void TryGetEvent_RejectsInvalidSequence(
        long sequence)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MatchHistoryQueries.TryGetEvent(
                CreateSnapshot(),
                sequence,
                out _));
    }

    [Test]
    public void TryGetEvent_RejectsNullSnapshot()
    {
        Assert.Throws<ArgumentNullException>(() =>
            MatchHistoryQueries.TryGetEvent(
                null, 1, out _));
    }

    [Test]
    public void TryGetEvent_HandlesEmptySnapshot()
    {
        Assert.That(
            MatchHistoryQueries.TryGetEvent(
                CreateEmptySnapshot(),
                1,
                out var gameplayEvent),
            Is.False);

        Assert.That(gameplayEvent, Is.Null);
    }

    [TestCase(GameplayEventType.CardDrawn, 2)]
    [TestCase(GameplayEventType.CardPlayed, 2)]
    [TestCase(GameplayEventType.TurnStarted, 2)]
    [TestCase(GameplayEventType.RoundStarted, 2)]
    [TestCase(GameplayEventType.RoundCompleted, 1)]
    [TestCase(GameplayEventType.MatchCompleted, 0)]
    public void GetByEventType_ReturnsMatchingEvents(
        GameplayEventType eventType,
        int expectedCount)
    {
        var results = MatchHistoryQueries.GetByEventType(
            CreateSnapshot(),
            eventType);

        Assert.That(results.Count, Is.EqualTo(expectedCount));

        foreach (var gameplayEvent in results)
        {
            Assert.That(
                gameplayEvent.EventType,
                Is.EqualTo(eventType));
        }
    }

    [TestCase(GameplayEventType.None)]
    [TestCase((GameplayEventType)(-1))]
    [TestCase((GameplayEventType)9999)]
    public void GetByEventType_RejectsInvalidType(
        GameplayEventType eventType)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MatchHistoryQueries.GetByEventType(
                CreateSnapshot(),
                eventType));
    }

    [Test]
    public void GetByEventType_RejectsNullSnapshot()
    {
        Assert.Throws<ArgumentNullException>(() =>
            MatchHistoryQueries.GetByEventType(
                null,
                GameplayEventType.CardDrawn));
    }

    [TestCase(0, 1)]
    [TestCase(1, 4)]
    [TestCase(2, 5)]
    [TestCase(3, 1)]
    [TestCase(4, 0)]
    [TestCase(int.MaxValue, 0)]
    public void GetByTurn_ReturnsMatchingEvents(
        int turnNumber,
        int expectedCount)
    {
        var results = MatchHistoryQueries.GetByTurn(
            CreateSnapshot(),
            turnNumber);

        Assert.That(results.Count, Is.EqualTo(expectedCount));

        foreach (var gameplayEvent in results)
        {
            Assert.That(
                gameplayEvent.TurnNumber,
                Is.EqualTo(turnNumber));
        }
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void GetByTurn_RejectsNegativeTurn(
        int turnNumber)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MatchHistoryQueries.GetByTurn(
                CreateSnapshot(),
                turnNumber));
    }

    [Test]
    public void GetByTurn_RejectsNullSnapshot()
    {
        Assert.Throws<ArgumentNullException>(() =>
            MatchHistoryQueries.GetByTurn(null, 1));
    }

    [TestCase(0, 0)]
    [TestCase(1, 10)]
    [TestCase(2, 1)]
    [TestCase(3, 0)]
    [TestCase(int.MaxValue, 0)]
    public void GetByRound_ReturnsMatchingEvents(
        int roundNumber,
        int expectedCount)
    {
        var results = MatchHistoryQueries.GetByRound(
            CreateSnapshot(),
            roundNumber);

        Assert.That(results.Count, Is.EqualTo(expectedCount));

        foreach (var gameplayEvent in results)
        {
            Assert.That(
                gameplayEvent.RoundNumber,
                Is.EqualTo(roundNumber));
        }
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void GetByRound_RejectsNegativeRound(
        int roundNumber)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MatchHistoryQueries.GetByRound(
                CreateSnapshot(),
                roundNumber));
    }

    [Test]
    public void GetByRound_RejectsNullSnapshot()
    {
        Assert.Throws<ArgumentNullException>(() =>
            MatchHistoryQueries.GetByRound(null, 1));
    }

    [TestCase(0, 4)]
    [TestCase(1, 4)]
    public void GetBySourcePlayer_ReturnsMatchingEvents(
        int playerIndex,
        int expectedCount)
    {
        var results =
            MatchHistoryQueries.GetBySourcePlayer(
                CreateSnapshot(),
                playerIndex);

        Assert.That(results.Count, Is.EqualTo(expectedCount));

        foreach (var gameplayEvent in results)
        {
            Assert.That(
                gameplayEvent.SourcePlayerIndex,
                Is.EqualTo(playerIndex));
        }
    }

    [TestCase(0, 0)]
    [TestCase(1, 2)]
    public void GetByTargetPlayer_ReturnsMatchingEvents(
        int playerIndex,
        int expectedCount)
    {
        var results =
            MatchHistoryQueries.GetByTargetPlayer(
                CreateSnapshot(),
                playerIndex);

        Assert.That(results.Count, Is.EqualTo(expectedCount));

        foreach (var gameplayEvent in results)
        {
            Assert.That(
                gameplayEvent.TargetPlayerIndex,
                Is.EqualTo(playerIndex));
        }
    }

    [TestCase(0, 4)]
    [TestCase(1, 5)]
    public void GetByParticipant_ReturnsMatchingEvents(
        int playerIndex,
        int expectedCount)
    {
        var results =
            MatchHistoryQueries.GetByParticipant(
                CreateSnapshot(),
                playerIndex);

        Assert.That(results.Count, Is.EqualTo(expectedCount));

        foreach (var gameplayEvent in results)
        {
            Assert.That(
                gameplayEvent.SourcePlayerIndex ==
                    playerIndex ||
                gameplayEvent.TargetPlayerIndex ==
                    playerIndex,
                Is.True);
        }
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void ParticipantQueries_RejectInvalidPlayer(
        int playerIndex)
    {
        var snapshot = CreateSnapshot();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MatchHistoryQueries.GetBySourcePlayer(
                snapshot, playerIndex));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MatchHistoryQueries.GetByTargetPlayer(
                snapshot, playerIndex));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MatchHistoryQueries.GetByParticipant(
                snapshot, playerIndex));
    }

    [Test]
    public void ParticipantQueries_RejectNullSnapshot()
    {
        Assert.Throws<ArgumentNullException>(() =>
            MatchHistoryQueries.GetBySourcePlayer(null, 0));

        Assert.Throws<ArgumentNullException>(() =>
            MatchHistoryQueries.GetByTargetPlayer(null, 0));

        Assert.Throws<ArgumentNullException>(() =>
            MatchHistoryQueries.GetByParticipant(null, 0));
    }

    [Test]
    public void GetByParticipant_DoesNotDuplicateSelfTarget()
    {
        var results =
            MatchHistoryQueries.GetByParticipant(
                CreateSnapshot(),
                1);

        int selfTargetCount = 0;

        foreach (var gameplayEvent in results)
        {
            if (gameplayEvent.SequenceNumber == 8)
                selfTargetCount++;
        }

        Assert.That(selfTargetCount, Is.EqualTo(1));
    }

    [Test]
    public void GetByParticipant_IncludesTargetOnlyActivity()
    {
        var results =
            MatchHistoryQueries.GetByParticipant(
                CreateSnapshot(),
                1);

        bool found = false;

        foreach (var gameplayEvent in results)
        {
            if (gameplayEvent.SequenceNumber == 4)
                found = true;
        }

        Assert.That(found, Is.True);
    }

    [TestCase(1L, 1L, 1)]
    [TestCase(1L, 11L, 11)]
    [TestCase(3L, 5L, 3)]
    [TestCase(11L, 11L, 1)]
    [TestCase(10L, 100L, 2)]
    [TestCase(1L, long.MaxValue, 11)]
    [TestCase(12L, 20L, 0)]
    [TestCase(long.MaxValue, long.MaxValue, 0)]
    public void GetBySequenceRange_ReturnsInclusiveRange(
        long first,
        long last,
        int expectedCount)
    {
        var results =
            MatchHistoryQueries.GetBySequenceRange(
                CreateSnapshot(),
                first,
                last);

        Assert.That(results.Count, Is.EqualTo(expectedCount));

        for (int i = 0; i < results.Count; i++)
        {
            Assert.That(
                results[i].SequenceNumber,
                Is.EqualTo(first + i));
        }
    }

    [TestCase(0L, 1L)]
    [TestCase(-1L, 1L)]
    [TestCase(1L, 0L)]
    [TestCase(1L, -1L)]
    [TestCase(5L, 4L)]
    public void GetBySequenceRange_RejectsInvalidRange(
        long first,
        long last)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MatchHistoryQueries.GetBySequenceRange(
                CreateSnapshot(),
                first,
                last));
    }

    [Test]
    public void GetBySequenceRange_RejectsNullSnapshot()
    {
        Assert.Throws<ArgumentNullException>(() =>
            MatchHistoryQueries.GetBySequenceRange(
                null, 1, 10));
    }

    [Test]
    public void AllFilters_HandleEmptySnapshot()
    {
        var snapshot = CreateEmptySnapshot();

        Assert.That(
            MatchHistoryQueries.GetByEventType(
                snapshot,
                GameplayEventType.CardDrawn),
            Is.Empty);

        Assert.That(
            MatchHistoryQueries.GetByTurn(snapshot, 1),
            Is.Empty);

        Assert.That(
            MatchHistoryQueries.GetByRound(snapshot, 1),
            Is.Empty);

        Assert.That(
            MatchHistoryQueries.GetBySourcePlayer(
                snapshot, 0),
            Is.Empty);

        Assert.That(
            MatchHistoryQueries.GetByTargetPlayer(
                snapshot, 0),
            Is.Empty);

        Assert.That(
            MatchHistoryQueries.GetByParticipant(
                snapshot, 0),
            Is.Empty);

        Assert.That(
            MatchHistoryQueries.GetBySequenceRange(
                snapshot, 1, 10),
            Is.Empty);
    }

    [Test]
    public void AllFilters_PreserveChronologicalOrder()
    {
        var snapshot = CreateSnapshot();

        var results = new[]
        {
            MatchHistoryQueries.GetByEventType(
                snapshot, GameplayEventType.CardDrawn),

            MatchHistoryQueries.GetByTurn(snapshot, 1),

            MatchHistoryQueries.GetByRound(snapshot, 1),

            MatchHistoryQueries.GetBySourcePlayer(
                snapshot, 0),

            MatchHistoryQueries.GetByTargetPlayer(
                snapshot, 1),

            MatchHistoryQueries.GetByParticipant(
                snapshot, 1),

            MatchHistoryQueries.GetBySequenceRange(
                snapshot, 1, 11)
        };

        foreach (var collection in results)
        {
            long previous = 0;

            foreach (var gameplayEvent in collection)
            {
                Assert.That(
                    gameplayEvent.SequenceNumber,
                    Is.GreaterThan(previous));

                previous = gameplayEvent.SequenceNumber;
            }
        }
    }

    [Test]
    public void AllFilters_ReturnReadOnlyCollections()
    {
        var snapshot = CreateSnapshot();

        var results = new[]
        {
            MatchHistoryQueries.GetByEventType(
                snapshot, GameplayEventType.CardDrawn),

            MatchHistoryQueries.GetByTurn(snapshot, 1),

            MatchHistoryQueries.GetByRound(snapshot, 1),

            MatchHistoryQueries.GetBySourcePlayer(
                snapshot, 0),

            MatchHistoryQueries.GetByTargetPlayer(
                snapshot, 1),

            MatchHistoryQueries.GetByParticipant(
                snapshot, 1),

            MatchHistoryQueries.GetBySequenceRange(
                snapshot, 1, 11)
        };

        foreach (var collection in results)
        {
            var list = (IList<GameplayEvent>)collection;

            Assert.That(list.IsReadOnly, Is.True);

            Assert.Throws<NotSupportedException>(() =>
                list.Clear());
        }
    }

    [Test]
    public void Queries_PreserveOriginalEventReferences()
    {
        var snapshot = CreateSnapshot();

        var results =
            MatchHistoryQueries.GetByEventType(
                snapshot,
                GameplayEventType.CardDrawn);

        Assert.That(
            results[0],
            Is.SameAs(snapshot.Events[2]));

        Assert.That(
            results[1],
            Is.SameAs(snapshot.Events[6]));
    }

    [Test]
    public void Queries_DoNotModifySnapshot()
    {
        var snapshot = CreateSnapshot();

        var first = snapshot.FirstEvent;
        var last = snapshot.LastEvent;

        MatchHistoryQueries.GetByParticipant(snapshot, 1);
        MatchHistoryQueries.GetByTurn(snapshot, 1);
        MatchHistoryQueries.GetBySequenceRange(
            snapshot, 2, 5);

        Assert.That(snapshot.Count, Is.EqualTo(11));
        Assert.That(snapshot.FirstEvent, Is.SameAs(first));
        Assert.That(snapshot.LastEvent, Is.SameAs(last));
    }

    [Test]
    public void Queries_AreUnaffectedByLaterHistoryAppend()
    {
        var history = CreateHistory();

        var snapshot = history.CreateSnapshot();

        history.Append(new GameplayEvent(
            MatchId,
            12,
            GameplayEventType.CardDrawn,
            3,
            2,
            0,
            payload: new CardGameplayEventPayload(
                "CardC", 3)));

        var earlierResults =
            MatchHistoryQueries.GetByEventType(
                snapshot,
                GameplayEventType.CardDrawn);

        var laterResults =
            MatchHistoryQueries.GetByEventType(
                history.CreateSnapshot(),
                GameplayEventType.CardDrawn);

        Assert.That(earlierResults.Count, Is.EqualTo(2));
        Assert.That(laterResults.Count, Is.EqualTo(3));
    }
}