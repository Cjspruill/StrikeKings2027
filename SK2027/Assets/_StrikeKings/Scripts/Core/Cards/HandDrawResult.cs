using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class HandDrawResult
    {
        public int RequestedCount { get; }

        public DrawResult DeckResult { get; }

        public int AllowedCount =>
            DeckResult.RequestedCount;

        public int DrawnCount =>
            DeckResult.DrawnCount;

        public int CapacityBlockedCount =>
            RequestedCount - AllowedCount;

        public int RemainingDeckDemand =>
            DeckResult.RemainingCount;

        public int RemainingCount =>
            RequestedCount - DrawnCount;

        public IReadOnlyList<CardInstance> DrawnCards =>
            DeckResult.DrawnCards;

        public bool TransactionRejected =>
            DeckResult.TransactionRejected;

        public bool WasCapacityLimited =>
            CapacityBlockedCount > 0;

        public bool RequiresDeckRefresh =>
            !TransactionRejected &&
            RemainingDeckDemand > 0;

        public bool HasDrawnCards =>
            DrawnCount > 0;

        public bool IsComplete =>
            !TransactionRejected &&
            RemainingCount == 0;

        public bool IsAllowedDrawComplete =>
            DeckResult.IsComplete;

        internal HandDrawResult(
            int requestedCount,
            DrawResult deckResult)
        {
            if (requestedCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requestedCount));
            }

            DeckResult = deckResult ??
                throw new ArgumentNullException(
                    nameof(deckResult));

            if (deckResult.RequestedCount >
                requestedCount)
            {
                throw new ArgumentException(
                    "Allowed draw exceeds original request.",
                    nameof(deckResult));
            }

            RequestedCount = requestedCount;
        }
    }
}