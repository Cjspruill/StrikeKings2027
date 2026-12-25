using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class DrawResult
    {
        public int RequestedCount { get; }

        public IReadOnlyList<CardInstance> DrawnCards { get; }

        public int DrawnCount =>
            DrawnCards.Count;

        public int RemainingCount =>
            RequestedCount - DrawnCount;

        public bool TransactionRejected { get; }

        public bool IsComplete =>
            !TransactionRejected &&
            RemainingCount == 0;

        public bool IsPartial =>
            DrawnCount > 0 &&
            RemainingCount > 0;

        public bool HasDrawnCards =>
            DrawnCount > 0;

        internal DrawResult(
            int requestedCount,
            IReadOnlyList<CardInstance> drawnCards,
            bool transactionRejected = false)
        {
            if (requestedCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requestedCount));
            }

            if (drawnCards == null)
            {
                throw new ArgumentNullException(
                    nameof(drawnCards));
            }

            if (drawnCards.Count > requestedCount)
            {
                throw new ArgumentException(
                    "Drawn count exceeds requested count.",
                    nameof(drawnCards));
            }

            if (transactionRejected &&
                drawnCards.Count > 0)
            {
                throw new ArgumentException(
                    "Rejected transactions cannot contain drawn cards.",
                    nameof(drawnCards));
            }

            RequestedCount = requestedCount;

            DrawnCards =
                new List<CardInstance>(
                    drawnCards).AsReadOnly();

            TransactionRejected =
                transactionRejected;
        }
    }
}