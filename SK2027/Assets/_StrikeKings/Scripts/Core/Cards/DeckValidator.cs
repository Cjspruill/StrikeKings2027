using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class DeckValidator
    {
        private readonly DeckCompositionRules rules;

        public DeckCompositionRules Rules => rules;

        public DeckValidator(DeckCompositionRules rules)
        {
            this.rules = rules ??
                throw new ArgumentNullException(
                    nameof(rules));
        }

        public DeckValidationResult Validate(
            IReadOnlyList<CardData> cards)
        {
            if (cards == null)
            {
                throw new ArgumentNullException(
                    nameof(cards));
            }

            var errors =
                new List<DeckValidationError>();

            var definitions =
                new Dictionary<string, CardData>(
                    StringComparer.Ordinal);

            var quantities =
                new Dictionary<string, int>(
                    StringComparer.Ordinal);

            var duplicateIds =
                new HashSet<string>(
                    StringComparer.Ordinal);

            var invalidTypeIds =
                new HashSet<string>(
                    StringComparer.Ordinal);

            if (cards.Count == 0)
            {
                errors.Add(
                    new DeckValidationError(
                        DeckValidationErrorType.EmptyDeck,
                        "The deck contains no cards."));
            }

            if (cards.Count != rules.RequiredDeckSize)
            {
                errors.Add(
                    new DeckValidationError(
                        DeckValidationErrorType.InvalidDeckSize,
                        $"Expected {rules.RequiredDeckSize} cards, " +
                        $"but found {cards.Count}.",
                        expectedCount: rules.RequiredDeckSize,
                        actualCount: cards.Count));
            }

            for (int i = 0; i < cards.Count; i++)
            {
                CardData card = cards[i];

                if (card == null)
                {
                    errors.Add(
                        new DeckValidationError(
                            DeckValidationErrorType.NullCardDefinition,
                            $"Card at index {i} is null."));

                    continue;
                }

                string cardId = card.CardId;

                if (string.IsNullOrWhiteSpace(cardId))
                {
                    errors.Add(
                        new DeckValidationError(
                            DeckValidationErrorType.InvalidCardId,
                            $"Card at index {i} has an invalid ID."));

                    continue;
                }

                if (definitions.TryGetValue(
                    cardId,
                    out CardData existingDefinition))
                {
                    if (!ReferenceEquals(
                        existingDefinition,
                        card) &&
                        duplicateIds.Add(cardId))
                    {
                        errors.Add(
                            new DeckValidationError(
                                DeckValidationErrorType
                                    .DuplicateCardDefinition,
                                $"Multiple definitions use ID '{cardId}'.",
                                cardId));
                    }
                }
                else
                {
                    definitions.Add(cardId, card);
                }

                quantities.TryGetValue(
                    cardId,
                    out int currentCount);

                quantities[cardId] = currentCount + 1;

                bool validCardType =
                    Enum.IsDefined(
                        typeof(CardType),
                        card.CardType);

                bool hasRule = rules.TryGetRule(
                    cardId,
                    out DeckCompositionRule rule);

                bool incorrectType =
                    !validCardType ||
                    (hasRule &&
                     card.CardType != rule.CardType);

                if (incorrectType &&
                    invalidTypeIds.Add(cardId))
                {
                    string message = hasRule
                        ? $"Card '{cardId}' must have type " +
                          $"{rule.CardType}, but has {card.CardType}."
                        : $"Card '{cardId}' has an invalid card type.";

                    errors.Add(
                        new DeckValidationError(
                            DeckValidationErrorType.InvalidCardType,
                            message,
                            cardId));
                }
            }

            ValidateRequiredCards(
                quantities,
                errors);

            ValidateUnexpectedCards(
                quantities,
                errors);

            return new DeckValidationResult(
                cards.Count,
                errors);
        }

        private void ValidateRequiredCards(
            Dictionary<string, int> quantities,
            List<DeckValidationError> errors)
        {
            foreach (DeckCompositionRule rule in rules.Rules)
            {
                quantities.TryGetValue(
                    rule.CardId,
                    out int actualCount);

                if (actualCount == 0)
                {
                    errors.Add(
                        new DeckValidationError(
                            DeckValidationErrorType.MissingRequiredCard,
                            $"Required card '{rule.CardId}' is missing.",
                            rule.CardId,
                            rule.RequiredCount,
                            0));

                    continue;
                }

                if (actualCount != rule.RequiredCount)
                {
                    errors.Add(
                        new DeckValidationError(
                            DeckValidationErrorType.InvalidCardQuantity,
                            $"Card '{rule.CardId}' requires " +
                            $"{rule.RequiredCount} copies, " +
                            $"but has {actualCount}.",
                            rule.CardId,
                            rule.RequiredCount,
                            actualCount));
                }
            }
        }

        private void ValidateUnexpectedCards(
            Dictionary<string, int> quantities,
            List<DeckValidationError> errors)
        {
            foreach (var entry in quantities)
            {
                if (rules.ContainsCard(entry.Key))
                    continue;

                errors.Add(
                    new DeckValidationError(
                        DeckValidationErrorType.UnexpectedCard,
                        $"Card '{entry.Key}' is not permitted " +
                        "in this deck.",
                        entry.Key,
                        0,
                        entry.Value));
            }
        }
    }
}