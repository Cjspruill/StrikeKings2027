using System;
using System.Collections.Generic;
using UnityEngine;

namespace StrikeKings.Core
{
    public sealed class CardZoneManager
    {
        public const int EnergyZoneCapacity = 6;

        private readonly Dictionary<int, CardInstance>
            cards = new();

        private readonly Dictionary<int, CardZone>
            locations = new();

        private bool isPublishing;

        public int RegisteredCardCount => cards.Count;

        public event Action<CardInstance, CardZone, CardZone>
            OnCardZoneChanged;

        public event Action<IReadOnlyList<CardZoneChange>>
            OnTransactionCommitted;

        // Only explicitly tagged, committed gameplay operations are observed.
        // Raw transfers/registrations remain silent for analytics.
        internal event Action<GameplayEventType, CardInstance>
            OnGameplayCardCommitted;

        internal event Action<int, DeckRefreshResult>
            OnGameplayDeckRefreshed;

        internal bool IsPublishingChanges =>
    isPublishing;

        internal void RegisterCard(
            CardInstance card,
            CardZone initialZone)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (isPublishing)
            {
                throw new InvalidOperationException(
                    "Cannot register during notification.");
            }

            if (card == null)
            {
                throw new ArgumentNullException(
                    nameof(card));
            }

            if (!IsValidZone(initialZone))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(initialZone));
            }

            if (cards.ContainsKey(card.InstanceId))
            {
                throw new InvalidOperationException(
                    "Card instance is already registered.");
            }

            if (initialZone == CardZone.Energy)
            {
                if (card.CardType != CardType.Energy)
                {
                    throw new InvalidOperationException(
                        "Only Energy cards may enter Energy.");
                }

                if (GetZoneCount(
                    card.OwnerId,
                    CardZone.Energy) >= EnergyZoneCapacity)
                {
                    throw new InvalidOperationException(
                        "Energy capacity exceeded.");
                }
            }

            cards.Add(card.InstanceId, card);

            locations.Add(
                card.InstanceId,
                initialZone);

            PublishChanges(
                Array.AsReadOnly(new[]
                {
                    new CardZoneChange(
                        card,
                        CardZone.None,
                        initialZone)
                }));
        }

        public bool IsRegistered(int instanceId)
        {
            return cards.ContainsKey(instanceId);
        }

        public CardInstance GetCard(int instanceId)
        {
            if (!cards.TryGetValue(
                instanceId,
                out CardInstance card))
            {
                throw new KeyNotFoundException(
                    $"Unknown card: {instanceId}");
            }

            return card;
        }

        public CardZone GetZone(int instanceId)
        {
            if (!locations.TryGetValue(
                instanceId,
                out CardZone zone))
            {
                throw new KeyNotFoundException(
                    $"Unknown card: {instanceId}");
            }

            return zone;
        }

        public bool TryGetZone(
            int instanceId,
            out CardZone zone)
        {
            return locations.TryGetValue(
                instanceId,
                out zone);
        }

        internal bool TryTransferCard(
            int instanceId,
            CardZone expectedSource,
            CardZone destination)
        {
            return TryTransferCards(new[]
            {
                new CardTransferRequest(
                    instanceId,
                    expectedSource,
                    destination)
            });
        }

        internal bool TryTransferCards(
            IReadOnlyList<CardTransferRequest> requests)
        {
            return TryTransferCards(requests, null);
        }

        internal bool TryTransferCards(
            IReadOnlyList<CardTransferRequest> requests,
            Action beforeNotification)
        {
            return TryTransferCards(requests, beforeNotification, null);
        }

        internal bool TryTransferCard(
            int instanceId,
            CardZone expectedSource,
            CardZone destination,
            GameplayEventType eventType)
        {
            return TryTransferCards(new[]
            {
                new CardTransferRequest(instanceId, expectedSource, destination)
            }, null, eventType);
        }

        internal bool TryTransferCards(
            IReadOnlyList<CardTransferRequest> requests,
            GameplayEventType eventType)
        {
            return TryTransferCards(requests, null, eventType);
        }

        internal bool TryTransferCards(
            IReadOnlyList<CardTransferRequest> requests,
            Action beforeNotification,
            GameplayEventType? eventType)
        {
            if (GameplayObserverMutationGuard.IsActive || isPublishing)
                return false;

            if (!TryValidateTransaction(
                requests,
                out List<CardZoneChange> changes))
            {
                return false;
            }

            // Commit all validated card locations.
            foreach (CardZoneChange change in changes)
            {
                locations[change.Card.InstanceId] =
                    change.CurrentZone;
            }

            // Complete associated internal accounting
            // before observers receive notifications.
            beforeNotification?.Invoke();

            PublishChanges(changes.AsReadOnly());

            if (eventType.HasValue)
            {
                foreach (CardZoneChange change in changes)
                    ReportGameplayCard(eventType.Value, change.Card);
            }

            return true;
        }

        // Resolution is reported separately from disposal: a failed or
        // interrupted commitment can be discarded without resolving.
        internal void ReportGameplayCard(
            GameplayEventType eventType, CardInstance card)
        {
            var handlers = OnGameplayCardCommitted;
            if (handlers == null)
                return;

            foreach (Delegate subscriber in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<GameplayEventType, CardInstance>)subscriber)(
                        eventType, card);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        internal void ReportGameplayDeckRefresh(int ownerId, DeckRefreshResult result)
        {
            var handlers = OnGameplayDeckRefreshed;
            if (handlers == null)
                return;

            foreach (Delegate subscriber in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<int, DeckRefreshResult>)subscriber)(ownerId, result);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        public bool CanTransferCards(
            IReadOnlyList<CardTransferRequest> requests)
        {
            return !isPublishing &&
                TryValidateTransaction(requests, out _);
        }

        private bool TryValidateTransaction(
            IReadOnlyList<CardTransferRequest> requests,
            out List<CardZoneChange> changes)
        {
            changes = new List<CardZoneChange>();

            if (requests == null || requests.Count == 0)
                return false;

            var seenCards = new HashSet<int>();

            var energyDeltas =
                new Dictionary<int, int>();

            foreach (CardTransferRequest request in requests)
            {
                if (!seenCards.Add(request.InstanceId))
                    return false;

                if (!IsValidZone(request.ExpectedSource) ||
                    !IsValidZone(request.Destination))
                {
                    return false;
                }

                if (request.ExpectedSource ==
                    request.Destination)
                {
                    return false;
                }

                if (!cards.TryGetValue(
                    request.InstanceId,
                    out CardInstance card))
                {
                    return false;
                }

                CardZone currentZone =
                    locations[request.InstanceId];

                if (currentZone != request.ExpectedSource)
                    return false;

                if (request.Destination == CardZone.Energy &&
                    card.CardType != CardType.Energy)
                {
                    return false;
                }

                if (currentZone == CardZone.Energy)
                {
                    AddEnergyDelta(
                        energyDeltas,
                        card.OwnerId,
                        -1);
                }

                if (request.Destination == CardZone.Energy)
                {
                    AddEnergyDelta(
                        energyDeltas,
                        card.OwnerId,
                        1);
                }

                changes.Add(new CardZoneChange(
                    card,
                    currentZone,
                    request.Destination));
            }

            foreach (var entry in energyDeltas)
            {
                int finalEnergy =
                    GetZoneCount(
                        entry.Key,
                        CardZone.Energy) + entry.Value;

                if (finalEnergy < 0 ||
                    finalEnergy > EnergyZoneCapacity)
                {
                    return false;
                }
            }

            return true;
        }

        private static void AddEnergyDelta(
            Dictionary<int, int> deltas,
            int ownerId,
            int amount)
        {
            deltas.TryGetValue(
                ownerId,
                out int current);

            deltas[ownerId] = current + amount;
        }

        public IReadOnlyList<CardInstance> GetCardsInZone(
            int ownerId,
            CardZone zone)
        {
            ValidateZoneQuery(ownerId, zone);

            var result = new List<CardInstance>();

            foreach (var entry in cards)
            {
                CardInstance card = entry.Value;

                if (card.OwnerId == ownerId &&
                    locations[entry.Key] == zone)
                {
                    result.Add(card);
                }
            }

            result.Sort((a, b) =>
                a.InstanceId.CompareTo(b.InstanceId));

            return result.AsReadOnly();
        }

        public int GetZoneCount(
            int ownerId,
            CardZone zone)
        {
            ValidateZoneQuery(ownerId, zone);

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

        private void PublishChanges(
            IReadOnlyList<CardZoneChange> changes)
        {
            isPublishing = true;

            try
            {
                foreach (CardZoneChange change in changes)
                {
                    var handlers = OnCardZoneChanged;

                    if (handlers == null)
                        continue;

                    foreach (Delegate subscriber in
                        handlers.GetInvocationList())
                    {
                        try
                        {
                            var callback =
                                (Action<CardInstance,
                                CardZone, CardZone>)subscriber;

                            callback(
                                change.Card,
                                change.PreviousZone,
                                change.CurrentZone);
                        }
                        catch (Exception exception)
                        {
                            Debug.LogException(exception);
                        }
                    }
                }

                var transactionHandlers =
                    OnTransactionCommitted;

                if (transactionHandlers != null)
                {
                    foreach (Delegate subscriber in
                        transactionHandlers.GetInvocationList())
                    {
                        try
                        {
                            var callback =
                                (Action<IReadOnlyList<
                                    CardZoneChange>>)subscriber;

                            callback(changes);
                        }
                        catch (Exception exception)
                        {
                            Debug.LogException(exception);
                        }
                    }
                }
            }
            finally
            {
                isPublishing = false;
            }
        }

        private static bool IsValidZone(CardZone zone)
        {
            return zone != CardZone.None &&
                Enum.IsDefined(typeof(CardZone), zone);
        }

        private static void ValidateZoneQuery(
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
        public bool CanRegisterCards(
    IReadOnlyList<CardRegistrationRequest> requests)
        {
            return !isPublishing &&
                TryValidateRegistration(requests, out _);
        }

        internal bool TryRegisterCards(
            IReadOnlyList<CardRegistrationRequest> requests)
        {
            if (GameplayObserverMutationGuard.IsActive || isPublishing)
                return false;

            if (!TryValidateRegistration(
                requests,
                out List<CardZoneChange> changes))
            {
                return false;
            }

            var committedChanges = changes.AsReadOnly();

            // Commit every validated card before notifying observers.
            foreach (CardZoneChange change in changes)
            {
                CardInstance card = change.Card;

                cards.Add(
                    card.InstanceId,
                    card);

                locations.Add(
                    card.InstanceId,
                    change.CurrentZone);
            }

            PublishChanges(committedChanges);

            return true;
        }

        private bool TryValidateRegistration(
            IReadOnlyList<CardRegistrationRequest> requests,
            out List<CardZoneChange> changes)
        {
            changes = new List<CardZoneChange>();

            if (requests == null || requests.Count == 0)
                return false;

            var seenIds = new HashSet<int>();

            var energyDeltas =
                new Dictionary<int, int>();

            foreach (CardRegistrationRequest request in requests)
            {
                CardInstance card = request.Card;

                if (card == null)
                    return false;

                if (!IsValidZone(request.InitialZone))
                    return false;

                if (cards.ContainsKey(card.InstanceId))
                    return false;

                if (!seenIds.Add(card.InstanceId))
                    return false;

                if (request.InitialZone == CardZone.Energy)
                {
                    if (card.CardType != CardType.Energy)
                        return false;

                    AddEnergyDelta(
                        energyDeltas,
                        card.OwnerId,
                        1);
                }

                changes.Add(
                    new CardZoneChange(
                        card,
                        CardZone.None,
                        request.InitialZone));
            }

            foreach (var entry in energyDeltas)
            {
                long finalEnergy =
                    (long)GetZoneCount(
                        entry.Key,
                        CardZone.Energy) + entry.Value;

                if (finalEnergy > EnergyZoneCapacity)
                    return false;
            }

            return true;
        }
    }
}
