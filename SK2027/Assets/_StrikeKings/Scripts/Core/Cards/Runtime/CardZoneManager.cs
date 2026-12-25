using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class CardZoneManager
    {
        private readonly Dictionary<int, CardInstance> cards =
            new();

        private readonly Dictionary<int, CardZone> locations =
            new();

        public int RegisteredCardCount => cards.Count;

        public event Action<CardInstance, CardZone, CardZone>
            OnCardZoneChanged;

        public void RegisterCard(
            CardInstance card,
            CardZone initialZone)
        {
            if (card == null)
                throw new ArgumentNullException(nameof(card));

            if (!IsValidZone(initialZone))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(initialZone));
            }

            if (cards.ContainsKey(card.InstanceId))
            {
                throw new InvalidOperationException(
                    $"Card instance {card.InstanceId} " +
                    "is already registered.");
            }

            cards.Add(card.InstanceId, card);
            locations.Add(card.InstanceId, initialZone);

            OnCardZoneChanged?.Invoke(
                card,
                CardZone.None,
                initialZone);
        }

        public bool IsRegistered(int instanceId)
        {
            return cards.ContainsKey(instanceId);
        }

        public CardInstance GetCard(int instanceId)
        {
            if (cards.TryGetValue(instanceId, out var card))
                return card;

            throw new KeyNotFoundException(
                $"Card instance {instanceId} is not registered.");
        }

        public CardZone GetZone(int instanceId)
        {
            if (locations.TryGetValue(instanceId, out var zone))
                return zone;

            throw new KeyNotFoundException(
                $"Card instance {instanceId} is not registered.");
        }

        public bool TryGetZone(
            int instanceId,
            out CardZone zone)
        {
            return locations.TryGetValue(instanceId, out zone);
        }

        public bool TryTransferCard(
            int instanceId,
            CardZone expectedSource,
            CardZone destination)
        {
            if (!IsValidZone(expectedSource) ||
                !IsValidZone(destination))
            {
                return false;
            }

            if (expectedSource == destination)
                return false;

            if (!locations.TryGetValue(
                instanceId,
                out CardZone currentZone))
            {
                return false;
            }

            if (currentZone != expectedSource)
                return false;

            CardInstance card = cards[instanceId];

            locations[instanceId] = destination;

            OnCardZoneChanged?.Invoke(
                card,
                currentZone,
                destination);

            return true;
        }

        public IReadOnlyList<CardInstance> GetCardsInZone(
            int ownerId,
            CardZone zone)
        {
            ValidateQuery(ownerId, zone);

            var result = new List<CardInstance>();

            foreach (var entry in cards)
            {
                CardInstance card = entry.Value;

                if (card.OwnerId != ownerId)
                    continue;

                if (locations[entry.Key] != zone)
                    continue;

                result.Add(card);
            }

            result.Sort((a, b) =>
                a.InstanceId.CompareTo(b.InstanceId));

            return result.AsReadOnly();
        }

        public int GetZoneCount(
            int ownerId,
            CardZone zone)
        {
            ValidateQuery(ownerId, zone);

            int count = 0;

            foreach (var entry in cards)
            {
                if (entry.Value.OwnerId == ownerId &&
                    locations[entry.Key] == zone)
                {
                    count++;
                }
            }

            return count;
        }

        private static void ValidateQuery(
            int ownerId,
            CardZone zone)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            if (!IsValidZone(zone))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(zone));
            }
        }

        private static bool IsValidZone(CardZone zone)
        {
            return zone != CardZone.None &&
                   Enum.IsDefined(typeof(CardZone), zone);
        }
    }
}