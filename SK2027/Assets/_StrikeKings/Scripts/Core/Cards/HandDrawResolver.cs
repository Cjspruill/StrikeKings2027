using System;

namespace StrikeKings.Core
{
    public sealed class HandDrawResolver
    {
        private readonly DeckManager deckManager;
        private readonly HandManager handManager;

        public int OwnerId =>
            handManager.OwnerId;

        internal DeckManager DeckManager =>
            deckManager;

        internal HandManager HandManager =>
            handManager;

        internal CardZoneManager ZoneManager =>
            handManager.ZoneManager;

        internal int AvailableCapacity =>
            handManager.AvailableCapacity;

        internal bool IsDeckDisposed =>
            deckManager.IsDisposed;

        public HandDrawResolver(
            DeckManager deckManager,
            HandManager handManager)
        {
            this.deckManager = deckManager ??
                throw new ArgumentNullException(
                    nameof(deckManager));

            this.handManager = handManager ??
                throw new ArgumentNullException(
                    nameof(handManager));

            if (deckManager.OwnerId != handManager.OwnerId)
            {
                throw new ArgumentException(
                    "Deck and hand must share an owner.");
            }

            if (!ReferenceEquals(
                deckManager.ZoneManager,
                handManager.ZoneManager))
            {
                throw new ArgumentException(
                    "Deck and hand must share a zone manager.");
            }
        }

        internal int GetAllowedDrawCount(
            int requestedCount,
            DrawPolicy policy)
        {
            if (requestedCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requestedCount));
            }

            switch (policy)
            {
                case DrawPolicy.RespectHandLimit:

                    return handManager
                        .GetAcceptableCardCount(
                            requestedCount);

                case DrawPolicy.Unrestricted:

                    return requestedCount;

                default:

                    throw new ArgumentOutOfRangeException(
                        nameof(policy));
            }
        }

        internal HandDrawResult DrawCards(
            int requestedCount)
        {
            return DrawCards(
                requestedCount,
                DrawPolicy.RespectHandLimit);
        }

        internal HandDrawResult DrawCards(
            int requestedCount,
            DrawPolicy policy)
        {
            int allowedCount = GetAllowedDrawCount(
                requestedCount,
                policy);

            DrawResult deckResult =
                deckManager.DrawCards(allowedCount);

            return new HandDrawResult(
                requestedCount,
                deckResult);
        }
    }
}