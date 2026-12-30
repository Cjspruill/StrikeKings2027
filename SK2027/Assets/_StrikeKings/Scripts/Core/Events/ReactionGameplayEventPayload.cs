using System;

namespace StrikeKings.Core
{
    public sealed class ReactionGameplayEventPayload
        : GameplayEventPayload
    {
        public long ReactionWindowId { get; }

        public long ReactionId { get; }

        public string ReactionType { get; }

        public string CardId { get; }

        public long? CardInstanceId { get; }

        public bool HasCard =>
            CardInstanceId.HasValue;

        public ReactionGameplayEventPayload(
            long reactionWindowId,
            long reactionId,
            string reactionType,
            string cardId = null,
            long? cardInstanceId = null)
        {
            if (reactionWindowId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reactionWindowId));
            }

            if (reactionId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reactionId));
            }

            if (string.IsNullOrWhiteSpace(reactionType))
            {
                throw new ArgumentException(
                    "Reaction type is required.",
                    nameof(reactionType));
            }

            if (cardId != null &&
                string.IsNullOrWhiteSpace(cardId))
            {
                throw new ArgumentException(
                    "Card ID cannot be blank.",
                    nameof(cardId));
            }

            if (cardInstanceId.HasValue &&
                cardInstanceId.Value <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(cardInstanceId));
            }

            if ((cardId != null) !=
                cardInstanceId.HasValue)
            {
                throw new ArgumentException(
                    "Card identifiers must be " +
                    "provided together.");
            }

            ReactionWindowId = reactionWindowId;
            ReactionId = reactionId;
            ReactionType = reactionType;

            CardId = cardId;
            CardInstanceId = cardInstanceId;
        }
    }
}