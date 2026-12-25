using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class CatalogDeckValidator
    {
        private readonly CardDatabase database;
        private readonly DeckValidator compositionValidator;

        public DeckCompositionRules Rules =>
            compositionValidator.Rules;

        public string DataRevision =>
            database.DataRevision;

        public CatalogDeckValidator(
            CardDatabase database,
            DeckCompositionRules rules)
        {
            this.database = database ??
                throw new ArgumentNullException(
                    nameof(database));

            compositionValidator =
                new DeckValidator(rules);
        }

        public DeckValidationResult Validate(
            IReadOnlyList<CardData> cards)
        {
            if (cards == null)
            {
                throw new ArgumentNullException(
                    nameof(cards));
            }

            database.Initialize();

            DeckValidationResult compositionResult =
                compositionValidator.Validate(cards);

            var errors =
                new List<DeckValidationError>(
                    compositionResult.Errors);

            var missingCatalogIds =
                new HashSet<string>(
                    StringComparer.Ordinal);

            var nonAuthoritativeIds =
                new HashSet<string>(
                    StringComparer.Ordinal);

            foreach (CardData card in cards)
            {
                if (card == null)
                    continue;

                string cardId = card.CardId;

                if (string.IsNullOrWhiteSpace(cardId))
                    continue;

                if (!database.TryGetCard(
                    cardId,
                    out CardData authoritativeCard))
                {
                    if (missingCatalogIds.Add(cardId))
                    {
                        errors.Add(
                            new DeckValidationError(
                                DeckValidationErrorType
                                    .CardNotInActiveCatalog,
                                $"Card '{cardId}' is not in " +
                                "the active card catalog.",
                                cardId));
                    }

                    continue;
                }

                if (!ReferenceEquals(
                    authoritativeCard,
                    card) &&
                    nonAuthoritativeIds.Add(cardId))
                {
                    errors.Add(
                        new DeckValidationError(
                            DeckValidationErrorType
                                .NonAuthoritativeDefinition,
                            $"Card '{cardId}' does not reference " +
                            "the authoritative catalog definition.",
                            cardId));
                }
            }

            return new DeckValidationResult(
                cards.Count,
                errors);
        }
    }
}