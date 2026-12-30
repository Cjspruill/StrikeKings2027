using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class PlayerState : IDisposable
    {
        private bool isDisposed;

        public int PlayerId { get; }

        public FighterInstance Fighter { get; }

        public FighterAbilityController AbilityController { get; }

        public FighterAbilityResolver AbilityResolver { get; }

        public EffectController Effects { get; }

        public EnergySystem Energy { get; }

        public DurabilitySystem Durability { get; }

        public ResourceTransactionResolver ResourceResolver { get; }

        public CardZoneManager ZoneManager { get; }

        public PlayerCardManager Cards { get; }

        public bool IsDisposed =>
            isDisposed;

        public bool IsActive =>
            Durability.IsActive;

        public bool IsDefeated =>
            Durability.IsDefeated;

        public int HandCount =>
            Cards.HandCount;

        public int DeckCount =>
            Cards.DeckCount;

        public int DiscardCount =>
            Cards.DiscardCount;

        public int HandLimit =>
            Cards.HandLimit;

        public int RequiredCleanupDiscardCount =>
            Cards.RequiredCleanupDiscardCount;

        public bool RequiresHandCleanup =>
            Cards.RequiresHandCleanup;

        public PlayerCardOperationResolver CardOperations
        {
            get;
        }

        public PlayerState(
            int playerId,
            FighterData fighterDefinition,
            CardZoneManager zoneManager)
            : this(
                playerId,
                fighterDefinition,
                zoneManager,
                new Random())
        {
        }

        public PlayerState(
            int playerId,
            FighterData fighterDefinition,
            CardZoneManager zoneManager,
            Random random)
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

            if (random == null)
            {
                throw new ArgumentNullException(
                    nameof(random));
            }

            PlayerId = playerId;

            Fighter = new FighterInstance(
                playerId,
                fighterDefinition);

            AbilityController =
                new FighterAbilityController(Fighter);

            AbilityResolver =
                new FighterAbilityResolver(
                    AbilityController);

            Effects =
                new EffectController(playerId);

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

            Cards = new PlayerCardManager(
                PlayerId,
                ZoneManager,
                AbilityResolver,
                ResourceResolver,
                random);

            CardOperations =
                new PlayerCardOperationResolver(this);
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

        public void Dispose()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (isDisposed)
                return;

            isDisposed = true;

            Effects.Dispose();

            Cards.Dispose();
        }
    }
}
