using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class EnergySystem
    {
        public const int MaxEnergy =
            CardZoneManager.EnergyZoneCapacity;

        public const int BasePlacementAllowance = 2;

        private readonly CardZoneManager zoneManager;

        private int placementAllowance =
            BasePlacementAllowance;

        private Func<int?> turnPlacementAllowanceEvaluator;

        internal CardZoneManager ZoneManager =>
            zoneManager;

        public int OwnerId { get; }

        public int EnergyPlacedThisTurn
        {
            get;
            private set;
        }

        public int PlacementAllowance =>
            turnPlacementAllowanceEvaluator?.Invoke()
                ?? placementAllowance;

        public int AvailableEnergy =>
            zoneManager.GetZoneCount(
                OwnerId,
                CardZone.Energy);

        public int RemainingCapacity =>
            Math.Max(0, MaxEnergy - AvailableEnergy);

        public int RemainingPlacementAllowance =>
            Math.Max(
                0,
                PlacementAllowance - EnergyPlacedThisTurn);

        public bool IsFull =>
            AvailableEnergy >= MaxEnergy;

        public EnergySystem(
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

        public IReadOnlyList<CardInstance> GetEnergyCards()
        {
            return zoneManager.GetCardsInZone(
                OwnerId,
                CardZone.Energy);
        }

        public bool CanAfford(int amount)
        {
            return amount >= 0 &&
                   AvailableEnergy >= amount;
        }

        public bool CanPlaceEnergy(int instanceId)
        {
            if (IsFull ||
                RemainingPlacementAllowance <= 0)
            {
                return false;
            }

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

            return card.OwnerId == OwnerId &&
                   card.CardType == CardType.Energy;
        }

        internal bool TryPlaceEnergy(int instanceId)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!CanPlaceEnergy(instanceId))
                return false;

            var requests = new[]
            {
                new CardTransferRequest(
                    instanceId,
                    CardZone.Hand,
                    CardZone.Energy)
            };

            return zoneManager.TryTransferCards(
                requests,
                () => EnergyPlacedThisTurn++,
                GameplayEventType.CardPlayed);
        }

        internal void SetPlacementAllowance(int allowance)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (allowance < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(allowance));
            }

            placementAllowance = allowance;
        }

        internal void SetTurnPlacementAllowanceEvaluator(
            Func<int?> evaluator)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            turnPlacementAllowanceEvaluator =
                evaluator ??
                throw new ArgumentNullException(
                    nameof(evaluator));
        }

        internal void OnOwnerTurnStarted()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            EnergyPlacedThisTurn = 0;

            placementAllowance =
                BasePlacementAllowance;

            turnPlacementAllowanceEvaluator = null;
        }
    }
}
