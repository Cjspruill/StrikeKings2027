using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class HandManager
    {
        private readonly CardZoneManager zoneManager;
        internal CardZoneManager ZoneManager =>
    zoneManager;

        private readonly FighterAbilityResolver
            abilityResolver;

        public HandCapacityModifiers CapacityModifiers
        {
            get;
        } = new();

        public int OwnerId =>
            abilityResolver.OwnerId;

        public int Count =>
            zoneManager.GetZoneCount(
                OwnerId,
                CardZone.Hand);

        public int BaseHandLimit =>
            abilityResolver.GetBaseHandLimit();

        public int HandLimit =>
            CapacityModifiers.CalculateEffectiveLimit(
                BaseHandLimit);

        public int AvailableCapacity =>
            Math.Max(0, HandLimit - Count);

        public int ExcessCount =>
            Math.Max(0, Count - HandLimit);

        public bool IsEmpty =>
            Count == 0;

        public bool IsFull =>
            Count >= HandLimit;

        public bool IsOverCapacity =>
            Count > HandLimit;

        public HandManager(
            CardZoneManager zoneManager,
            FighterAbilityResolver abilityResolver)
        {
            this.zoneManager = zoneManager ??
                throw new ArgumentNullException(
                    nameof(zoneManager));

            this.abilityResolver = abilityResolver ??
                throw new ArgumentNullException(
                    nameof(abilityResolver));
        }

        internal IReadOnlyList<CardInstance> GetCards()
        {
            return zoneManager.GetCardsInZone(
                OwnerId,
                CardZone.Hand);
        }

        public bool ContainsCard(int instanceId)
        {
            if (!zoneManager.TryGetZone(
                instanceId,
                out CardZone zone))
            {
                return false;
            }

            if (zone != CardZone.Hand)
                return false;

            CardInstance card =
                zoneManager.GetCard(instanceId);

            return card.OwnerId == OwnerId;
        }

        public bool CanAcceptCards(int quantity)
        {
            if (quantity < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(quantity));
            }

            return quantity <= AvailableCapacity;
        }

        public int GetAcceptableCardCount(
            int requestedCount)
        {
            if (requestedCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requestedCount));
            }

            return Math.Min(
                requestedCount,
                AvailableCapacity);
        }
    }
}