using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class HandCleanupResult
    {
        public HandCleanupOutcome Outcome { get; }

        public int HandCountBefore { get; }

        public int HandCountAfter { get; }

        public int HandLimit { get; }

        public IReadOnlyList<CardInstance> DiscardedCards
        {
            get;
        }

        public int RequiredDiscardCount =>
            Math.Max(0, HandCountBefore - HandLimit);

        public int RemainingExcessCount =>
            Math.Max(0, HandCountAfter - HandLimit);

        public int DiscardedCount =>
            DiscardedCards.Count;

        public bool IsComplete =>
            (Outcome == HandCleanupOutcome.Completed ||
             Outcome == HandCleanupOutcome.NoCleanupRequired) &&
            RemainingExcessCount == 0;

        public bool SelectionRejected =>
            Outcome == HandCleanupOutcome.InvalidSelection;

        public bool TransactionRejected =>
            Outcome == HandCleanupOutcome.TransactionRejected;

        internal HandCleanupResult(
            HandCleanupOutcome outcome,
            int handCountBefore,
            int handCountAfter,
            int handLimit,
            IReadOnlyList<CardInstance> discardedCards)
        {
            if (handCountBefore < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(handCountBefore));
            }

            if (handCountAfter < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(handCountAfter));
            }

            if (handLimit < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(handLimit));
            }

            if (discardedCards == null)
            {
                throw new ArgumentNullException(
                    nameof(discardedCards));
            }

            Outcome = outcome;
            HandCountBefore = handCountBefore;
            HandCountAfter = handCountAfter;
            HandLimit = handLimit;

            DiscardedCards =
                new List<CardInstance>(
                    discardedCards).AsReadOnly();
        }
    }
}