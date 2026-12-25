using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class PlayerState
    {
        public int PlayerId { get; }

        public FighterInstance Fighter { get; }

        public FighterAbilityController AbilityController { get; }

        public FighterAbilityResolver AbilityResolver { get; }

        public EnergySystem Energy { get; }

        public DurabilitySystem Durability { get; }

        public ResourceTransactionResolver ResourceResolver { get; }

        public CardZoneManager ZoneManager { get; }

        public bool IsActive =>
            Durability.IsActive;

        public bool IsDefeated =>
            Durability.IsDefeated;

        public int HandCount =>
            GetZoneCount(CardZone.Hand);

        public int DeckCount =>
            GetZoneCount(CardZone.DrawPile);

        public int DiscardCount =>
            GetZoneCount(CardZone.DiscardPile);

        public PlayerState(
            int playerId,
            FighterData fighterDefinition,
            CardZoneManager zoneManager)
        {
            if (playerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(playerId));
            }

            if (fighterDefinition == null)
            {
                throw new ArgumentNullException(
                    nameof(fighterDefinition));
            }

            ZoneManager = zoneManager ??
                throw new ArgumentNullException(
                    nameof(zoneManager));

            PlayerId = playerId;

            Fighter = new FighterInstance(
                playerId,
                fighterDefinition);

            AbilityController =
                new FighterAbilityController(Fighter);

            AbilityResolver =
                new FighterAbilityResolver(
                    AbilityController);

            Energy = new EnergySystem(
                playerId,
                ZoneManager);

            Durability = new DurabilitySystem(
                Fighter);

            ResourceResolver =
     new ResourceTransactionResolver(
         AbilityResolver,
         Energy,
         Durability);
        }

        public int GetZoneCount(CardZone zone)
        {
            return ZoneManager.GetZoneCount(
                PlayerId,
                zone);
        }

        public IReadOnlyList<CardInstance> GetCardsInZone(
            CardZone zone)
        {
            return ZoneManager.GetCardsInZone(
                PlayerId,
                zone);
        }
    }
}