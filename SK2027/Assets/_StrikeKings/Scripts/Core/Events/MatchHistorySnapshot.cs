using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal sealed class MatchHistorySnapshot
    {
        internal Guid MatchId { get; }

        internal IReadOnlyList<GameplayEvent> Events { get; }

        internal int Count => Events.Count;

        internal bool HasEvents => Count > 0;

        internal GameplayEvent FirstEvent =>
            HasEvents ? Events[0] : null;

        internal GameplayEvent LastEvent =>
            HasEvents ? Events[Count - 1] : null;

        internal long LastSequenceNumber =>
            LastEvent?.SequenceNumber ?? 0L;

        internal MatchHistorySnapshot(
            Guid matchId,
            IEnumerable<GameplayEvent> source)
        {
            if (matchId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Match ID cannot be empty.",
                    nameof(matchId));
            }

            if (source == null)
            {
                throw new ArgumentNullException(
                    nameof(source));
            }

            var copy = new List<GameplayEvent>();

            long expectedSequence = 1;

            foreach (var gameplayEvent in source)
            {
                if (gameplayEvent == null)
                {
                    throw new ArgumentException(
                        "History cannot contain null events.",
                        nameof(source));
                }

                if (gameplayEvent.MatchId != matchId)
                {
                    throw new ArgumentException(
                        "Event belongs to a different match.",
                        nameof(source));
                }

                if (gameplayEvent.SequenceNumber !=
                    expectedSequence)
                {
                    throw new ArgumentException(
                        "History sequences must be consecutive.",
                        nameof(source));
                }

                copy.Add(gameplayEvent);

                expectedSequence++;
            }

            MatchId = matchId;

            Events = copy.AsReadOnly();
        }
    }
}