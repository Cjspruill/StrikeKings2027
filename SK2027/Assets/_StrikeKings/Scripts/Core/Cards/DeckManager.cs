using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class DeckManager : IDisposable
    {
        private readonly CardZoneManager zoneManager;
        internal CardZoneManager ZoneManager =>
    zoneManager;
        internal bool IsDisposed =>
    isDisposed;
        private readonly Random random;

        private readonly List<CardInstance> orderedCards =
            new();

        private bool isDisposed;

        public int OwnerId { get; }

        public int Count =>
            zoneManager.GetZoneCount(
                OwnerId,
                CardZone.DrawPile);

        public bool IsEmpty => Count == 0;

        public DeckManager(
            int ownerId,
            CardZoneManager zoneManager,
            Random random)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            this.zoneManager = zoneManager ??
                throw new ArgumentNullException(
                    nameof(zoneManager));

            this.random = random ??
                throw new ArgumentNullException(
                    nameof(random));

            OwnerId = ownerId;

            Synchronize();

            zoneManager.OnTransactionCommitted +=
                HandleTransactionCommitted;
        }

        private void Synchronize()
        {
            var registeredCards =
                zoneManager.GetCardsInZone(
                    OwnerId,
                    CardZone.DrawPile);

            var registeredIds = new HashSet<int>();

            foreach (var card in registeredCards)
            {
                registeredIds.Add(card.InstanceId);
            }

            orderedCards.RemoveAll(card =>
                !registeredIds.Contains(card.InstanceId));

            var orderedIds = new HashSet<int>();

            foreach (var card in orderedCards)
            {
                orderedIds.Add(card.InstanceId);
            }

            foreach (var card in registeredCards)
            {
                if (orderedIds.Add(card.InstanceId))
                {
                    orderedCards.Add(card);
                }
            }
        }

        private void HandleTransactionCommitted(
            IReadOnlyList<CardZoneChange> changes)
        {
            if (isDisposed)
                return;

            foreach (var change in changes)
            {
                if (change.Card.OwnerId != OwnerId)
                    continue;

                if (change.PreviousZone ==
                    CardZone.DrawPile)
                {
                    orderedCards.RemoveAll(card =>
                        card.InstanceId ==
                        change.Card.InstanceId);
                }

                if (change.CurrentZone ==
                    CardZone.DrawPile)
                {
                    bool alreadyPresent =
                        orderedCards.Exists(card =>
                            card.InstanceId ==
                            change.Card.InstanceId);

                    if (!alreadyPresent)
                    {
                        orderedCards.Add(change.Card);
                    }
                }
            }
        }

        internal void Shuffle()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            ThrowIfDisposed();

            Synchronize();

            ShuffleUtility.Shuffle(
                orderedCards,
                random);
        }

        internal IReadOnlyList<CardInstance>
            GetOrderedCards()
        {
            ThrowIfDisposed();

            Synchronize();

            return new List<CardInstance>(
                orderedCards).AsReadOnly();
        }

        // Narrow Editor-only initialization hook. It cannot stack a
        // running deck, operate on a different match, or publish transfers.
        internal bool TryPrioritizeDevelopmentOpeningCards(MatchController controller,
            IReadOnlyList<string> requested)
        {
#if UNITY_EDITOR
            if (GameplayObserverMutationGuard.IsActive || isDisposed ||
                zoneManager.IsPublishingChanges || controller == null ||
                controller.IsDisposed || !controller.IsInitializingMatch ||
                controller.Status != MatchStatus.Initializing ||
                controller.DevelopmentScenarioId == null ||
                (!ReferenceEquals(controller.PlayerOne.Cards.Deck, this) &&
                 !ReferenceEquals(controller.PlayerTwo.Cards.Deck, this)) ||
                !ReferenceEquals(controller.ZoneManager, zoneManager) ||
                Count != StrikeKingsDeckManifest.RequiredDeckSize || requested == null)
                return false;
            if (requested.Count == 0) return true;
            if (requested.Count != StartingHandInitializer.StartingHandSize) return false;

            Synchronize();
            var remaining = new List<CardInstance>(orderedCards);
            var prefix = new List<CardInstance>(requested.Count);
            foreach (var id in requested)
            {
                int index = remaining.FindIndex(card => string.Equals(card.CardId, id, StringComparison.Ordinal));
                if (index < 0) return false;
                prefix.Add(remaining[index]);
                remaining.RemoveAt(index);
            }
            // The order changes only after the full requested hand is valid.
            orderedCards.Clear();
            orderedCards.AddRange(prefix);
            orderedCards.AddRange(remaining);
            return true;
#else
            return false;
#endif
        }

        internal bool TryPeekTopCard(
            out CardInstance card)
        {
            ThrowIfDisposed();

            Synchronize();

            if (orderedCards.Count == 0)
            {
                card = null;
                return false;
            }

            card = orderedCards[0];

            return true;
        }

        internal bool TryDrawCard(
            out CardInstance card)
        {
            DrawResult result = DrawCards(1);

            if (!result.IsComplete)
            {
                card = null;
                return false;
            }

            card = result.DrawnCards[0];

            return true;
        }

        internal DrawResult DrawCards(
            int requestedCount)
        {
            ThrowIfDisposed();

            if (requestedCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requestedCount));
            }

            if (requestedCount == 0)
            {
                return new DrawResult(
                    0,
                    Array.Empty<CardInstance>());
            }

            Synchronize();

            int availableCount = Math.Min(
                requestedCount,
                orderedCards.Count);

            if (availableCount == 0)
            {
                return new DrawResult(
                    requestedCount,
                    Array.Empty<CardInstance>());
            }

            var candidates =
                new List<CardInstance>(
                    availableCount);

            var requests =
                new List<CardTransferRequest>(
                    availableCount);

            for (int i = 0; i < availableCount; i++)
            {
                CardInstance card = orderedCards[i];

                candidates.Add(card);

                requests.Add(
                    new CardTransferRequest(
                        card.InstanceId,
                        CardZone.DrawPile,
                        CardZone.Hand));
            }

            bool committed =
                zoneManager.TryTransferCards(requests, GameplayEventType.CardDrawn);

            if (!committed)
            {
                return new DrawResult(
                    requestedCount,
                    Array.Empty<CardInstance>(),
                    true);
            }

            return new DrawResult(
                requestedCount,
                candidates);
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(
                    nameof(DeckManager));
            }
        }

        public void Dispose()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (isDisposed)
                return;

            isDisposed = true;

            zoneManager.OnTransactionCommitted -=
                HandleTransactionCommitted;

            orderedCards.Clear();
        }
    }
}
