using System;

namespace StrikeKings.Core
{
    public sealed class GameplayEvent
    {
        public Guid MatchId { get; }

        public long SequenceNumber { get; }

        public GameplayEventType EventType { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public int? SourcePlayerIndex { get; }

        public int? TargetPlayerIndex { get; }

        public GameplayEventPayload Payload { get; }

        public bool HasSourcePlayer =>
            SourcePlayerIndex.HasValue;

        public bool HasTargetPlayer =>
            TargetPlayerIndex.HasValue;

        public bool HasPayload =>
            Payload != null;

        public GameplayEvent(
            Guid matchId,
            long sequenceNumber,
            GameplayEventType eventType,
            int turnNumber,
            int roundNumber,
            int? sourcePlayerIndex = null,
            int? targetPlayerIndex = null,
            GameplayEventPayload payload = null)
        {
            if (matchId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Match ID cannot be empty.",
                    nameof(matchId));
            }

            if (sequenceNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sequenceNumber));
            }

            if (eventType == GameplayEventType.None ||
                !Enum.IsDefined(
                    typeof(GameplayEventType),
                    eventType))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(eventType));
            }

            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            if (roundNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(roundNumber));
            }

            ValidatePlayerIndex(
                sourcePlayerIndex,
                nameof(sourcePlayerIndex));

            ValidatePlayerIndex(
                targetPlayerIndex,
                nameof(targetPlayerIndex));

            GameplayEventPayloadValidator.Validate(
                eventType,
                payload);

            MatchId = matchId;
            SequenceNumber = sequenceNumber;
            EventType = eventType;

            TurnNumber = turnNumber;
            RoundNumber = roundNumber;

            SourcePlayerIndex = sourcePlayerIndex;
            TargetPlayerIndex = targetPlayerIndex;

            Payload = payload;
        }

        public bool TryGetPayload<T>(out T payload)
            where T : GameplayEventPayload
        {
            payload = Payload as T;

            return payload != null;
        }

        public T GetPayload<T>()
            where T : GameplayEventPayload
        {
            if (TryGetPayload<T>(out var payload))
                return payload;

            throw new InvalidOperationException(
                $"Event {EventType} does not contain " +
                $"a {typeof(T).Name}.");
        }

        private static void ValidatePlayerIndex(
            int? playerIndex,
            string parameterName)
        {
            if (!playerIndex.HasValue)
                return;

            if (playerIndex.Value < 0 ||
                playerIndex.Value > 1)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName);
            }
        }
    }
}