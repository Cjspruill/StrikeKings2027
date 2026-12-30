using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class DiscardManager
    {
        private readonly CardZoneManager zoneManager;

        public int OwnerId { get; }

        internal CardZoneManager ZoneManager =>
            zoneManager;

        public int Count =>
            zoneManager.GetZoneCount(
                OwnerId,
                CardZone.DiscardPile);

        public bool IsEmpty =>
            Count == 0;

        public DiscardManager(
            int ownerId,
            CardZoneManager zoneManager)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            this.zoneManager = zoneManager ??
                throw new ArgumentNullException(
                    nameof(zoneManager));

            OwnerId = ownerId;
        }

        internal IReadOnlyList<CardInstance> GetCards()
        {
            return zoneManager.GetCardsInZone(
                OwnerId,
                CardZone.DiscardPile);
        }

        internal IReadOnlyList<CardInstance> GetCards(
            CardType cardType)
        {
            ValidateCardType(cardType);

            var result = new List<CardInstance>();

            foreach (CardInstance card in GetCards())
            {
                if (card.CardType == cardType)
                {
                    result.Add(card);
                }
            }

            return result.AsReadOnly();
        }

        public int GetCardCount(CardType cardType)
        {
            return GetCards(cardType).Count;
        }

        public bool ContainsCard(int instanceId)
        {
            if (!zoneManager.TryGetZone(
                instanceId,
                out CardZone zone))
            {
                return false;
            }

            if (zone != CardZone.DiscardPile)
                return false;

            CardInstance card =
                zoneManager.GetCard(instanceId);

            return card.OwnerId == OwnerId;
        }

        internal bool TryGetCard(
            int instanceId,
            out CardInstance card)
        {
            card = null;

            if (!ContainsCard(instanceId))
                return false;

            card = zoneManager.GetCard(instanceId);

            return true;
        }

        internal bool CanDiscardCard(
            int instanceId,
            CardZone expectedSource)
        {
            if (!IsValidDiscardSource(expectedSource))
                return false;

            if (!zoneManager.TryGetZone(
                instanceId,
                out CardZone currentZone))
            {
                return false;
            }

            if (currentZone != expectedSource)
                return false;

            CardInstance card =
                zoneManager.GetCard(instanceId);

            return card.OwnerId == OwnerId;
        }

        internal bool TryDiscardCard(
            int instanceId,
            CardZone expectedSource)
        {
            return TryDiscardCards(
                new[] { instanceId },
                expectedSource);
        }

        internal bool TryDiscardCards(
            IReadOnlyList<int> instanceIds,
            CardZone expectedSource)
        {
            if (instanceIds == null)
                return false;

            if (instanceIds.Count == 0)
                return false;

            if (!IsValidDiscardSource(expectedSource))
                return false;

            var seenCards = new HashSet<int>();

            var requests =
                new List<CardTransferRequest>(
                    instanceIds.Count);

            foreach (int instanceId in instanceIds)
            {
                if (!seenCards.Add(instanceId))
                    return false;

                if (!CanDiscardCard(
                    instanceId,
                    expectedSource))
                {
                    return false;
                }

                requests.Add(
                    new CardTransferRequest(
                        instanceId,
                        expectedSource,
                        CardZone.DiscardPile));
            }

            return zoneManager.TryTransferCards(
                requests, GameplayEventType.CardDiscarded);
        }

        internal IReadOnlyList<CardTransferRequest>
            CreateRecycleRequests()
        {
            var cards = GetCards();

            var requests =
                new List<CardTransferRequest>(
                    cards.Count);

            foreach (CardInstance card in cards)
            {
                requests.Add(
                    new CardTransferRequest(
                        card.InstanceId,
                        CardZone.DiscardPile,
                        CardZone.DrawPile));
            }

            return requests.AsReadOnly();
        }

        private static void ValidateCardType(
            CardType cardType)
        {
            if (!Enum.IsDefined(
                typeof(CardType),
                cardType))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(cardType));
            }
        }

        private static bool IsValidDiscardSource(
            CardZone source)
        {
            switch (source)
            {
                case CardZone.Hand:
                case CardZone.Energy:
                case CardZone.CommittedAttack:
                case CardZone.Resolving:
                    return true;

                default:
                    return false;
            }
        }
    }
}
