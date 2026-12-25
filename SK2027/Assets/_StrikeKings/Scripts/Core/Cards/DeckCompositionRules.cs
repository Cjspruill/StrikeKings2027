using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class DeckCompositionRules
    {
        private readonly Dictionary<
            string, DeckCompositionRule> rulesById;

        public IReadOnlyList<DeckCompositionRule>
            Rules
        { get; }

        public int RequiredDeckSize { get; }

        public int UniqueCardCount =>
            Rules.Count;

        public DeckCompositionRules(
            IReadOnlyList<DeckCompositionRule> rules)
        {
            if (rules == null)
            {
                throw new ArgumentNullException(
                    nameof(rules));
            }

            if (rules.Count == 0)
            {
                throw new ArgumentException(
                    "At least one composition rule is required.",
                    nameof(rules));
            }

            rulesById =
                new Dictionary<string, DeckCompositionRule>(
                    StringComparer.Ordinal);

            var snapshot =
                new List<DeckCompositionRule>(
                    rules.Count);

            int totalCount = 0;

            foreach (var rule in rules)
            {
                if (rule == null)
                {
                    throw new ArgumentException(
                        "Composition rules cannot contain null.",
                        nameof(rules));
                }

                if (rulesById.ContainsKey(rule.CardId))
                {
                    throw new ArgumentException(
                        $"Duplicate composition rule: {rule.CardId}",
                        nameof(rules));
                }

                rulesById.Add(
                    rule.CardId,
                    rule);

                snapshot.Add(rule);

                checked
                {
                    totalCount += rule.RequiredCount;
                }
            }

            RequiredDeckSize = totalCount;

            Rules = snapshot.AsReadOnly();
        }

        public bool ContainsCard(string cardId)
        {
            if (string.IsNullOrWhiteSpace(cardId))
                return false;

            return rulesById.ContainsKey(cardId);
        }

        public bool TryGetRule(
            string cardId,
            out DeckCompositionRule rule)
        {
            if (string.IsNullOrWhiteSpace(cardId))
            {
                rule = null;
                return false;
            }

            return rulesById.TryGetValue(
                cardId,
                out rule);
        }

        public int GetRequiredCount(string cardId)
        {
            return TryGetRule(cardId, out var rule)
                ? rule.RequiredCount
                : 0;
        }

        public int GetRequiredCount(CardType cardType)
        {
            int count = 0;

            foreach (var rule in Rules)
            {
                if (rule.CardType == cardType)
                    count += rule.RequiredCount;
            }

            return count;
        }
    }
}