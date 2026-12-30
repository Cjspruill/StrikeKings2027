using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace StrikeKings.Core
{
    internal sealed class MatchHistory
    {
        private readonly List<GameplayEvent> events;

        private readonly ReadOnlyCollection<GameplayEvent>
            readOnlyEvents;

        internal Guid MatchId { get; }

        internal int Count =>
            events.Count;

        internal bool HasEvents =>
            Count > 0;

        internal IReadOnlyList<GameplayEvent> Events =>
            readOnlyEvents;

        internal GameplayEvent FirstEvent =>
            HasEvents ? events[0] : null;

        internal GameplayEvent LastEvent =>
            HasEvents ? events[Count - 1] : null;

        internal long LastSequenceNumber =>
            LastEvent?.SequenceNumber ?? 0L;

        internal MatchHistory(Guid matchId)
        {
            if (matchId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Match ID cannot be empty.",
                    nameof(matchId));
            }

            MatchId = matchId;

            events = new List<GameplayEvent>();

            readOnlyEvents = events.AsReadOnly();
        }

        internal void Append(GameplayEvent gameplayEvent)
        {
            ValidateAppend(gameplayEvent);

            events.Add(gameplayEvent);
        }

        internal MatchHistorySnapshot CreateSnapshot()
        {
            return new MatchHistorySnapshot(
                MatchId,
                events);
        }

        private void ValidateAppend(
            GameplayEvent gameplayEvent)
        {
            if (gameplayEvent == null)
            {
                throw new ArgumentNullException(
                    nameof(gameplayEvent));
            }

            if (gameplayEvent.MatchId != MatchId)
            {
                throw new ArgumentException(
                    "Event belongs to a different match.",
                    nameof(gameplayEvent));
            }

            if (LastSequenceNumber == long.MaxValue)
            {
                throw new InvalidOperationException(
                    "Match history sequence is exhausted.");
            }

            long expectedSequenceNumber =
                LastSequenceNumber + 1;

            if (gameplayEvent.SequenceNumber !=
                expectedSequenceNumber)
            {
                throw new InvalidOperationException(
                    $"Expected event sequence " +
                    $"{expectedSequenceNumber}, but received " +
                    $"{gameplayEvent.SequenceNumber}.");
            }
        }
    }
}