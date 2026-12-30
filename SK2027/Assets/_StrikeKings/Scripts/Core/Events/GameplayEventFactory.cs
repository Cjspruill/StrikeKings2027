using System;

namespace StrikeKings.Core
{
    internal sealed class GameplayEventFactory
    {
        private readonly GameplayEventSequenceAllocator
            sequenceAllocator;

        internal Guid MatchId { get; }

        internal long LastSequenceNumber =>
            sequenceAllocator.LastAllocatedSequenceNumber;

        internal bool IsSequenceExhausted =>
            sequenceAllocator.IsExhausted;

        internal GameplayEventFactory(Guid matchId)
            : this(matchId, 0)
        {
        }

        internal GameplayEventFactory(
            Guid matchId,
            long lastSequenceNumber)
        {
            if (matchId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Match ID cannot be empty.",
                    nameof(matchId));
            }

            sequenceAllocator =
                new GameplayEventSequenceAllocator(
                    lastSequenceNumber);

            MatchId = matchId;
        }

        internal GameplayEvent Create(
            GameplayEventType eventType,
            int turnNumber,
            int roundNumber,
            int? sourcePlayerIndex = null,
            int? targetPlayerIndex = null,
            GameplayEventPayload payload = null)
        {
            long nextSequenceNumber =
                sequenceAllocator.PeekNext();

            var gameplayEvent = new GameplayEvent(
                MatchId,
                nextSequenceNumber,
                eventType,
                turnNumber,
                roundNumber,
                sourcePlayerIndex,
                targetPlayerIndex,
                payload);

            sequenceAllocator.AllocateNext();

            return gameplayEvent;
        }
    }
}