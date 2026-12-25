using System;
using System.Collections.Generic;
using UnityEngine;

namespace StrikeKings.Core
{
    [CreateAssetMenu(
        fileName = "CardDatabase",
        menuName = "Strike Kings/Databases/Card Database")]
    public sealed class CardDatabase : ScriptableObject
    {
        [Header("Version")]
        [SerializeField] private string dataRevision = "1.0.0";

        [Header("Card Catalog")]
        [SerializeField] private List<CardData> activeCards = new();
        [SerializeField] private List<CardData> excludedCards = new();

        private Dictionary<string, CardData> cardLookup;

        public string DataRevision => dataRevision;

        public IReadOnlyList<CardData> ActiveCards =>
            activeCards.AsReadOnly();

        public IReadOnlyList<CardData> ExcludedCards =>
            excludedCards.AsReadOnly();

        public int ActiveCardCount => activeCards.Count;

        public bool IsInitialized => cardLookup != null;

        public void Initialize()
        {
            cardLookup = null;

            if (string.IsNullOrWhiteSpace(dataRevision))
            {
                throw new InvalidOperationException(
                    "Card database requires a data revision.");
            }

            var lookup = new Dictionary<string, CardData>(
                StringComparer.Ordinal);

            var registeredIds = new HashSet<string>(
                StringComparer.Ordinal);

            foreach (CardData card in activeCards)
            {
                ValidateDefinition(card, registeredIds);
                lookup.Add(card.CardId, card);
            }

            foreach (CardData card in excludedCards)
            {
                ValidateDefinition(card, registeredIds);
            }

            cardLookup = lookup;
        }

        public bool TryGetCard(
            string cardId,
            out CardData card)
        {
            EnsureInitialized();

            card = null;

            if (string.IsNullOrWhiteSpace(cardId))
                return false;

            return cardLookup.TryGetValue(cardId, out card);
        }

        public CardData GetCard(string cardId)
        {
            if (TryGetCard(cardId, out CardData card))
                return card;

            throw new KeyNotFoundException(
                $"Active card '{cardId}' was not found.");
        }

        public bool ContainsCard(string cardId)
        {
            return TryGetCard(cardId, out _);
        }

        private void EnsureInitialized()
        {
            if (!IsInitialized)
                Initialize();
        }

        private static void ValidateDefinition(
            CardData card,
            HashSet<string> registeredIds)
        {
            if (card == null)
            {
                throw new InvalidOperationException(
                    "Card database contains a null definition.");
            }

            if (string.IsNullOrWhiteSpace(card.CardId))
            {
                throw new InvalidOperationException(
                    $"Card '{card.name}' has no valid ID.");
            }

            if (card.CardType == CardType.None)
            {
                throw new InvalidOperationException(
                    $"Card '{card.CardId}' has no valid type.");
            }

            if (!registeredIds.Add(card.CardId))
            {
                throw new InvalidOperationException(
                    $"Duplicate card ID: '{card.CardId}'.");
            }
        }

        private void OnEnable()
        {
            cardLookup = null;
        }

        private void OnValidate()
        {
            cardLookup = null;
        }
    }
}