using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal static class MatchHistoryQueries
    {
        internal static bool TryGetEvent(
            MatchHistorySnapshot snapshot,
            long sequenceNumber,
            out GameplayEvent gameplayEvent)
        {
            ValidateSnapshot(snapshot);

            if (sequenceNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sequenceNumber));
            }

            if (sequenceNumber > snapshot.Count)
            {
                gameplayEvent = null;

                return false;
            }

            gameplayEvent =
                snapshot.Events[(int)(sequenceNumber - 1)];

            return true;
        }

        internal static IReadOnlyList<GameplayEvent>
            GetByEventType(
                MatchHistorySnapshot snapshot,
                GameplayEventType eventType)
        {
            ValidateSnapshot(snapshot);

            if (eventType == GameplayEventType.None ||
                !Enum.IsDefined(
                    typeof(GameplayEventType),
                    eventType))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(eventType));
            }

            return Filter(
                snapshot,
                e => e.EventType == eventType);
        }

        internal static IReadOnlyList<GameplayEvent>
            GetByTurn(
                MatchHistorySnapshot snapshot,
                int turnNumber)
        {
            ValidateSnapshot(snapshot);

            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            return Filter(
                snapshot,
                e => e.TurnNumber == turnNumber);
        }

        internal static IReadOnlyList<GameplayEvent>
            GetByRound(
                MatchHistorySnapshot snapshot,
                int roundNumber)
        {
            ValidateSnapshot(snapshot);

            if (roundNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(roundNumber));
            }

            return Filter(
                snapshot,
                e => e.RoundNumber == roundNumber);
        }

        internal static IReadOnlyList<GameplayEvent>
            GetBySourcePlayer(
                MatchHistorySnapshot snapshot,
                int playerIndex)
        {
            ValidateSnapshot(snapshot);

            ValidatePlayerIndex(playerIndex);

            return Filter(
                snapshot,
                e => e.SourcePlayerIndex == playerIndex);
        }

        internal static IReadOnlyList<GameplayEvent>
            GetByTargetPlayer(
                MatchHistorySnapshot snapshot,
                int playerIndex)
        {
            ValidateSnapshot(snapshot);

            ValidatePlayerIndex(playerIndex);

            return Filter(
                snapshot,
                e => e.TargetPlayerIndex == playerIndex);
        }

        internal static IReadOnlyList<GameplayEvent>
            GetByParticipant(
                MatchHistorySnapshot snapshot,
                int playerIndex)
        {
            ValidateSnapshot(snapshot);

            ValidatePlayerIndex(playerIndex);

            return Filter(
                snapshot,
                e =>
                    e.SourcePlayerIndex == playerIndex ||
                    e.TargetPlayerIndex == playerIndex);
        }

        internal static IReadOnlyList<GameplayEvent>
            GetBySequenceRange(
                MatchHistorySnapshot snapshot,
                long firstSequenceNumber,
                long lastSequenceNumber)
        {
            ValidateSnapshot(snapshot);

            if (firstSequenceNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(firstSequenceNumber));
            }

            if (lastSequenceNumber <= 0 ||
                lastSequenceNumber < firstSequenceNumber)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(lastSequenceNumber));
            }

            var results = new List<GameplayEvent>();

            if (firstSequenceNumber > snapshot.Count)
                return results.AsReadOnly();

            int firstIndex =
                (int)(firstSequenceNumber - 1);

            int endExclusive =
                (int)Math.Min(
                    lastSequenceNumber,
                    snapshot.Count);

            for (int i = firstIndex;
                 i < endExclusive;
                 i++)
            {
                results.Add(snapshot.Events[i]);
            }

            return results.AsReadOnly();
        }

        private static IReadOnlyList<GameplayEvent> Filter(
            MatchHistorySnapshot snapshot,
            Predicate<GameplayEvent> predicate)
        {
            var results = new List<GameplayEvent>();

            foreach (var gameplayEvent in snapshot.Events)
            {
                if (predicate(gameplayEvent))
                    results.Add(gameplayEvent);
            }

            return results.AsReadOnly();
        }

        private static void ValidateSnapshot(
            MatchHistorySnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(
                    nameof(snapshot));
            }
        }

        private static void ValidatePlayerIndex(
            int playerIndex)
        {
            if (playerIndex < 0 || playerIndex > 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(playerIndex));
            }
        }
    }
}