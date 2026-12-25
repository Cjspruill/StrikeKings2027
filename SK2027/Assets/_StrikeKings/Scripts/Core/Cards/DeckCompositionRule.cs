using System;

namespace StrikeKings.Core
{
    public sealed class DeckCompositionRule
    {
        public string CardId { get; }

        public CardType CardType { get; }

        public int RequiredCount { get; }

        public DeckCompositionRule(
            string cardId,
            CardType cardType,
            int requiredCount)
        {
            if (string.IsNullOrWhiteSpace(cardId))
            {
                throw new ArgumentException(
                    "A card ID is required.",
                    nameof(cardId));
            }

            if (!Enum.IsDefined(
                typeof(CardType),
                cardType))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(cardType));
            }

            if (requiredCount <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requiredCount));
            }

            CardId = cardId;
            CardType = cardType;
            RequiredCount = requiredCount;
        }
    }
}