using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class DeckBuilder
    {
        private readonly CardDatabase database;
        private readonly DeckCompositionRules rules;

        private readonly CatalogDeckValidator validator;

        public DeckBuilder(
            CardDatabase database,
            DeckCompositionRules rules)
        {
            this.database = database ??
                throw new ArgumentNullException(
                    nameof(database));

            this.rules = rules ??
                throw new ArgumentNullException(
                    nameof(rules));

            validator = new CatalogDeckValidator(
                database,
                rules);
        }

        public IReadOnlyList<CardData> Build()
        {
            database.Initialize();

            var definitions =
                new List<CardData>(
                    rules.RequiredDeckSize);

            foreach (DeckCompositionRule rule in rules.Rules)
            {
                if (!database.TryGetCard(
                    rule.CardId,
                    out CardData definition))
                {
                    throw new InvalidOperationException(
                        $"Required card '{rule.CardId}' " +
                        "is missing from the active catalog.");
                }

                if (definition.CardType != rule.CardType)
                {
                    throw new InvalidOperationException(
                        $"Card '{rule.CardId}' has an " +
                        "incorrect catalog type.");
                }

                for (int i = 0; i < rule.RequiredCount; i++)
                {
                    definitions.Add(definition);
                }
            }

            DeckValidationResult result =
                validator.Validate(definitions);

            if (!result.IsValid)
            {
                throw new InvalidOperationException(
                    $"Deck construction failed with " +
                    $"{result.ErrorCount} validation errors.");
            }

            return definitions.AsReadOnly();
        }
    }
}