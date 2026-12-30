using System;
using System.Collections.Generic;
using System.Linq;

namespace StrikeKings.Core
{
    // S05: a named, immutable opening-hand fixture. The match settings
    // continue to own the seed, fighter selection, rules and timing.
    // A null/empty seat uses the ordinary seeded opening hand.
    public sealed class DevelopmentMatchScenario
    {
        public string ScenarioId { get; }
        public IReadOnlyList<string> PlayerOneOpeningCards { get; }
        public IReadOnlyList<string> PlayerTwoOpeningCards { get; }

        public DevelopmentMatchScenario(string scenarioId,
            IEnumerable<string> playerOneOpeningCards,
            IEnumerable<string> playerTwoOpeningCards = null)
        {
            if (!IsValidScenarioId(scenarioId))
                throw new ArgumentException("Use a scenario ID of 1–80 ASCII letters, digits, dots, underscores or hyphens.", nameof(scenarioId));

            var counts = StrikeKingsDeckManifest.CreateRules().Rules
                .ToDictionary(x => x.CardId, x => x.RequiredCount, StringComparer.Ordinal);
            ScenarioId = scenarioId;
            PlayerOneOpeningCards = ValidateHand(playerOneOpeningCards, counts, nameof(playerOneOpeningCards));
            PlayerTwoOpeningCards = ValidateHand(playerTwoOpeningCards, counts, nameof(playerTwoOpeningCards));
            if (PlayerOneOpeningCards.Count == 0 && PlayerTwoOpeningCards.Count == 0)
                throw new ArgumentException("A scenario requires at least one predefined opening hand.");
        }

        public static bool IsValidScenarioId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 80) return false;
            foreach (char ch in value)
                if (!((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') ||
                      (ch >= '0' && ch <= '9') || ch == '.' || ch == '_' || ch == '-'))
                    return false;
            return true;
        }

        private static IReadOnlyList<string> ValidateHand(IEnumerable<string> requested,
            Dictionary<string, int> available, string parameter)
        {
            var cards = requested == null ? Array.Empty<string>() :
                requested.Take(StartingHandInitializer.StartingHandSize + 1).ToArray();
            if (cards.Length == 0) return Array.AsReadOnly(cards);
            if (cards.Length != StartingHandInitializer.StartingHandSize)
                throw new ArgumentException("A predefined hand must contain exactly five cards.", parameter);

            var used = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var id in cards)
            {
                if (string.IsNullOrEmpty(id) || !available.TryGetValue(id, out int maximum))
                    throw new ArgumentException("Opening hand contains an unknown or excluded card ID.", parameter);
                used.TryGetValue(id, out int count);
                if (count >= maximum)
                    throw new ArgumentException("Opening hand exceeds the legal deck quantity for a card ID.", parameter);
                used[id] = count + 1;
            }
            return Array.AsReadOnly(cards);
        }
    }
}
