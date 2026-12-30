using System;

namespace StrikeKings.Core
{
    public sealed class CardGameplayEventPayload
        : GameplayEventPayload
    {
        public string CardId { get; }

        public long CardInstanceId { get; }

        public CardGameplayEventPayload(
            string cardId,
            long cardInstanceId)
        {
            if (string.IsNullOrWhiteSpace(cardId))
            {
                throw new ArgumentException(
                    "Card ID is required.",
                    nameof(cardId));
            }

            if (cardInstanceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(cardInstanceId));
            }

            CardId = cardId;
            CardInstanceId = cardInstanceId;
        }
    }
}