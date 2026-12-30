using System;

namespace StrikeKings.Core
{
    public sealed class DeckRefreshResolver
    {
        private readonly DeckManager deckManager;
        private readonly DiscardManager discardManager;

        private readonly ResourceTransactionResolver
            resourceResolver;

        private bool isResolving;

        public int OwnerId =>
            deckManager.OwnerId;

        internal CardZoneManager ZoneManager =>
    deckManager.ZoneManager;

        internal bool IsPlayerActive =>
            resourceResolver.IsActive;

        internal bool IsDeckDisposed =>
            deckManager.IsDisposed;

        public DeckRefreshResolver(
            DeckManager deckManager,
            DiscardManager discardManager,
            ResourceTransactionResolver resourceResolver)
        {
            this.deckManager = deckManager ??
                throw new ArgumentNullException(
                    nameof(deckManager));

            this.discardManager = discardManager ??
                throw new ArgumentNullException(
                    nameof(discardManager));

            this.resourceResolver = resourceResolver ??
                throw new ArgumentNullException(
                    nameof(resourceResolver));

            if (deckManager.OwnerId !=
                discardManager.OwnerId ||
                deckManager.OwnerId !=
                resourceResolver.OwnerId)
            {
                throw new ArgumentException(
                    "Refresh systems must share an owner.");
            }

            if (!ReferenceEquals(
                deckManager.ZoneManager,
                discardManager.ZoneManager) ||
                !ReferenceEquals(
                    deckManager.ZoneManager,
                    resourceResolver.ZoneManager))
            {
                throw new ArgumentException(
                    "Refresh systems must share a zone manager.");
            }
        }

        internal DeckRefreshEvaluation Evaluate(
            int remainingDrawDemand)
        {
            return DeckRefreshEvaluator.Evaluate(
                remainingDrawDemand,
                deckManager.Count,
                discardManager.Count,
                resourceResolver.AvailableEnergy,
                resourceResolver.CurrentDurability);
        }

        internal DeckRefreshResult TryRefresh(
            int remainingDrawDemand)
        {
            DeckRefreshEvaluation evaluation =
                Evaluate(remainingDrawDemand);

            if (isResolving || deckManager.IsDisposed)
            {
                return new DeckRefreshResult(
                    evaluation,
                    DeckRefreshOutcome.TransactionRejected);
            }

            if (!evaluation.CanRefresh)
            {
                return new DeckRefreshResult(
                    evaluation,
                    DeckRefreshOutcome.NotEligible);
            }

            if (!resourceResolver.IsActive)
            {
                return new DeckRefreshResult(
                    evaluation,
                    DeckRefreshOutcome.TransactionRejected);
            }

            isResolving = true;

            try
            {
                int recycledCardCount =
                    discardManager.Count;

                if (evaluation.CostType ==
                    DeckRefreshCostType.Energy)
                {
                    recycledCardCount +=
                        evaluation.CostAmount;
                }

                ResourceTransactionResult resourceResult =
                    resourceResolver.TryResolveDeckRefresh(
                        deckManager.Shuffle);

                if (!resourceResult.Success)
                {
                    return new DeckRefreshResult(
                        evaluation,
                        DeckRefreshOutcome.TransactionRejected,
                        resourceResult);
                }

                if (resourceResult.IsDefeated)
                {
                    return new DeckRefreshResult(
                        evaluation,
                        DeckRefreshOutcome.PlayerDefeated,
                        resourceResult);
                }

                var result = new DeckRefreshResult(
                    evaluation,
                    DeckRefreshOutcome.Refreshed,
                    resourceResult,
                    recycledCardCount);

                // A penalty-only empty refresh can report Refreshed in the
                // existing resolver even when no card was recycled. It is
                // not a DeckRefreshed analytics event (payload requires > 0).
                if (result.RecycledCardCount > 0)
                    ZoneManager.ReportGameplayDeckRefresh(OwnerId, result);
                return result;
            }
            finally
            {
                isResolving = false;
            }
        }
    }
}
