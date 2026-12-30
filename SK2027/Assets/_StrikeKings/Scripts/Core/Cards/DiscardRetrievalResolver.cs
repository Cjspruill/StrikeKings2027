using System;

namespace StrikeKings.Core
{
    public sealed class DiscardRetrievalResolver
    {
        private readonly DiscardManager discardManager;
        private readonly HandManager handManager;

        private bool isResolving;

        public int OwnerId =>
            discardManager.OwnerId;

        internal CardZoneManager ZoneManager =>
            discardManager.ZoneManager;

        public DiscardRetrievalResolver(
            DiscardManager discardManager,
            HandManager handManager)
        {
            this.discardManager = discardManager ??
                throw new ArgumentNullException(
                    nameof(discardManager));

            this.handManager = handManager ??
                throw new ArgumentNullException(
                    nameof(handManager));

            if (discardManager.OwnerId !=
                handManager.OwnerId)
            {
                throw new ArgumentException(
                    "Discard and hand must share an owner.");
            }

            if (!ReferenceEquals(
                discardManager.ZoneManager,
                handManager.ZoneManager))
            {
                throw new ArgumentException(
                    "Discard and hand must share a zone manager.");
            }
        }

        internal bool CanRetrieveCard(int instanceId)
        {
            return CanRetrieveCard(
                instanceId,
                DrawPolicy.RespectHandLimit);
        }

        internal bool CanRetrieveCard(
            int instanceId,
            DrawPolicy policy)
        {
            if (!Enum.IsDefined(
                typeof(DrawPolicy),
                policy))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(policy));
            }

            if (isResolving)
                return false;

            if (policy == DrawPolicy.RespectHandLimit &&
                !handManager.CanAcceptCards(1))
            {
                return false;
            }

            if (!discardManager.ContainsCard(instanceId))
                return false;

            return ZoneManager.CanTransferCards(
                new[]
                {
                    new CardTransferRequest(
                        instanceId,
                        CardZone.DiscardPile,
                        CardZone.Hand)
                });
        }

        internal bool TryRetrieveCard(
            int instanceId,
            out CardInstance card)
        {
            return TryRetrieveCard(
                instanceId,
                DrawPolicy.RespectHandLimit,
                out card);
        }

        internal bool TryRetrieveCard(
            int instanceId,
            DrawPolicy policy,
            out CardInstance card)
        {
            card = null;

            if (!CanRetrieveCard(instanceId, policy))
                return false;

            CardInstance candidate =
                ZoneManager.GetCard(instanceId);

            isResolving = true;

            try
            {
                bool committed =
                    ZoneManager.TryTransferCard(
                        instanceId,
                        CardZone.DiscardPile,
                        CardZone.Hand,
                        GameplayEventType.CardRetrieved);

                if (!committed)
                    return false;

                card = candidate;

                return true;
            }
            finally
            {
                isResolving = false;
            }
        }
    }
}
