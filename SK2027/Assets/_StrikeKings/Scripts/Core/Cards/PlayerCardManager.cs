using System;

namespace StrikeKings.Core
{
    public sealed class PlayerCardManager : IDisposable
    {
        private bool isDisposed;

        public int OwnerId { get; }

        public bool IsDisposed =>
            isDisposed;

        internal CardZoneManager ZoneManager { get; }

        public DeckManager Deck { get; }

        public HandManager Hand { get; }

        public DiscardManager Discard { get; }

        internal HandDrawResolver HandDraw { get; }

        internal DeckRefreshResolver DeckRefresh { get; }

        internal DrawSequenceResolver DrawSequence { get; }

        internal DiscardRetrievalResolver DiscardRetrieval
        {
            get;
        }

        internal HandCleanupResolver HandCleanup { get; }

        public int DeckCount =>
            Deck.Count;

        public int HandCount =>
            Hand.Count;

        public int DiscardCount =>
            Discard.Count;

        public int HandLimit =>
            Hand.HandLimit;

        public int RequiredCleanupDiscardCount =>
            Hand.ExcessCount;

        public bool RequiresHandCleanup =>
            RequiredCleanupDiscardCount > 0;

        public bool IsStartingHandInitialized
        {
            get;
            private set;
        }

        internal void MarkStartingHandInitialized()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            IsStartingHandInitialized = true;
        }

        public PlayerCardManager(
            int ownerId,
            CardZoneManager zoneManager,
            FighterAbilityResolver abilityResolver,
            ResourceTransactionResolver resourceResolver,
            Random random)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            if (zoneManager == null)
            {
                throw new ArgumentNullException(
                    nameof(zoneManager));
            }

            if (abilityResolver == null)
            {
                throw new ArgumentNullException(
                    nameof(abilityResolver));
            }

            if (resourceResolver == null)
            {
                throw new ArgumentNullException(
                    nameof(resourceResolver));
            }

            if (random == null)
            {
                throw new ArgumentNullException(
                    nameof(random));
            }

            if (abilityResolver.OwnerId != ownerId)
            {
                throw new ArgumentException(
                    "Ability resolver must share the card manager owner.",
                    nameof(abilityResolver));
            }

            if (resourceResolver.OwnerId != ownerId)
            {
                throw new ArgumentException(
                    "Resource resolver must share the card manager owner.",
                    nameof(resourceResolver));
            }

            if (!ReferenceEquals(
                resourceResolver.ZoneManager,
                zoneManager))
            {
                throw new ArgumentException(
                    "Resource resolver must share the card zone manager.",
                    nameof(resourceResolver));
            }

            OwnerId = ownerId;
            ZoneManager = zoneManager;

            Deck = new DeckManager(
                ownerId,
                zoneManager,
                random);

            try
            {
                Hand = new HandManager(
                    zoneManager,
                    abilityResolver);

                Discard = new DiscardManager(
                    ownerId,
                    zoneManager);

                HandDraw = new HandDrawResolver(
                    Deck,
                    Hand);

                DeckRefresh = new DeckRefreshResolver(
                    Deck,
                    Discard,
                    resourceResolver);

                DrawSequence = new DrawSequenceResolver(
                    HandDraw,
                    DeckRefresh);

                DiscardRetrieval = new DiscardRetrievalResolver(
                    Discard,
                    Hand);

                HandCleanup = new HandCleanupResolver(
                    Hand,
                    Discard);
            }
            catch
            {
                Deck.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (isDisposed)
                return;

            isDisposed = true;

            Deck.Dispose();
        }
    }
}
