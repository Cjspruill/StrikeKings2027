using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class HandCleanupResolver
    {
        private readonly HandManager handManager;
        private readonly DiscardManager discardManager;

        private bool isResolving;

        public int OwnerId =>
            handManager.OwnerId;

        public int HandLimit =>
            handManager.HandLimit;

        public int RequiredDiscardCount =>
            handManager.ExcessCount;

        public bool RequiresCleanup =>
            RequiredDiscardCount > 0;

        public HandCleanupResolver(
            HandManager handManager,
            DiscardManager discardManager)
        {
            this.handManager = handManager ??
                throw new ArgumentNullException(
                    nameof(handManager));

            this.discardManager = discardManager ??
                throw new ArgumentNullException(
                    nameof(discardManager));

            if (handManager.OwnerId !=
                discardManager.OwnerId)
            {
                throw new ArgumentException(
                    "Hand and discard must share an owner.");
            }

            if (!ReferenceEquals(
                handManager.ZoneManager,
                discardManager.ZoneManager))
            {
                throw new ArgumentException(
                    "Hand and discard must share a zone manager.");
            }
        }

        internal bool CanResolveCleanup(
            IReadOnlyList<int> selectedInstanceIds)
        {
            if (isResolving)
                return false;

            if (!TryCreateSelection(
                selectedInstanceIds,
                out var selectedCards))
            {
                return false;
            }

            if (selectedCards.Count == 0)
                return true;

            var requests =
                new List<CardTransferRequest>(
                    selectedCards.Count);

            foreach (CardInstance card in selectedCards)
            {
                requests.Add(
                    new CardTransferRequest(
                        card.InstanceId,
                        CardZone.Hand,
                        CardZone.DiscardPile));
            }

            return handManager.ZoneManager
                .CanTransferCards(requests);
        }

        internal HandCleanupResult ResolveCleanup(
            IReadOnlyList<int> selectedInstanceIds)
        {
            int handCountBefore = handManager.Count;
            int handLimit = handManager.HandLimit;

            HandCleanupResult Finish(
                HandCleanupOutcome outcome,
                IReadOnlyList<CardInstance> discardedCards)
            {
                return new HandCleanupResult(
                    outcome,
                    handCountBefore,
                    handManager.Count,
                    handLimit,
                    discardedCards);
            }

            if (isResolving)
            {
                return Finish(
                    HandCleanupOutcome.TransactionRejected,
                    Array.Empty<CardInstance>());
            }

            if (!TryCreateSelection(
                selectedInstanceIds,
                out var selectedCards))
            {
                return Finish(
                    HandCleanupOutcome.InvalidSelection,
                    Array.Empty<CardInstance>());
            }

            if (selectedCards.Count == 0)
            {
                return Finish(
                    HandCleanupOutcome.NoCleanupRequired,
                    Array.Empty<CardInstance>());
            }

            isResolving = true;

            try
            {
                var instanceIds =
                    new List<int>(selectedCards.Count);

                foreach (CardInstance card in selectedCards)
                {
                    instanceIds.Add(card.InstanceId);
                }

                bool committed =
                    discardManager.TryDiscardCards(
                        instanceIds,
                        CardZone.Hand);

                if (!committed)
                {
                    return Finish(
                        HandCleanupOutcome.TransactionRejected,
                        Array.Empty<CardInstance>());
                }

                return Finish(
                    HandCleanupOutcome.Completed,
                    selectedCards);
            }
            finally
            {
                isResolving = false;
            }
        }

        private bool TryCreateSelection(
            IReadOnlyList<int> selectedInstanceIds,
            out List<CardInstance> selectedCards)
        {
            selectedCards =
                new List<CardInstance>();

            if (selectedInstanceIds == null)
                return false;

            if (selectedInstanceIds.Count !=
                RequiredDiscardCount)
            {
                return false;
            }

            var seenIds = new HashSet<int>();

            foreach (int instanceId in selectedInstanceIds)
            {
                if (!seenIds.Add(instanceId))
                    return false;

                if (!handManager.ContainsCard(instanceId))
                    return false;

                CardInstance card =
                    handManager.ZoneManager.GetCard(
                        instanceId);

                selectedCards.Add(card);
            }

            return true;
        }
    }
}