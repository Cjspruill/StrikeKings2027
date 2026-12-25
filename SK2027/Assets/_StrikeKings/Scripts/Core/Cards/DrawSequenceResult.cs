using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class DrawSequenceResult
    {
        public int RequestedCount { get; }

        public DrawSequenceOutcome Outcome { get; }

        public IReadOnlyList<CardInstance>
            DrawnCards
        { get; }

        public IReadOnlyList<DeckRefreshResult>
            RefreshResults
        { get; }

        public int DrawnCount =>
            DrawnCards.Count;

        public int RemainingCount =>
            RequestedCount - DrawnCount;

        public bool IsComplete =>
            Outcome == DrawSequenceOutcome.Completed &&
            RemainingCount == 0;

        public bool IsPartial =>
            DrawnCount > 0 &&
            RemainingCount > 0;

        public bool HasDrawnCards =>
            DrawnCount > 0;

        public bool IsDefeated =>
            Outcome == DrawSequenceOutcome.PlayerDefeated;

        public bool TransactionRejected =>
            Outcome ==
            DrawSequenceOutcome.TransactionRejected;

        public int RefreshCount
        {
            get
            {
                int count = 0;

                foreach (var result in RefreshResults)
                {
                    if (result.WasRefreshed)
                        count++;
                }

                return count;
            }
        }

        public int EnergySpent
        {
            get
            {
                int total = 0;

                foreach (var result in RefreshResults)
                    total += result.EnergySpent;

                return total;
            }
        }

        public int DurabilityLost
        {
            get
            {
                int total = 0;

                foreach (var result in RefreshResults)
                    total += result.DurabilityLost;

                return total;
            }
        }

        internal DrawSequenceResult(
            int requestedCount,
            DrawSequenceOutcome outcome,
            IReadOnlyList<CardInstance> drawnCards,
            IReadOnlyList<DeckRefreshResult> refreshResults)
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

            if (refreshResults == null)
            {
                throw new ArgumentNullException(
                    nameof(refreshResults));
            }

            if (drawnCards.Count > requestedCount)
            {
                throw new ArgumentException(
                    "Drawn count exceeds requested count.",
                    nameof(drawnCards));
            }

            RequestedCount = requestedCount;
            Outcome = outcome;

            DrawnCards =
                new List<CardInstance>(
                    drawnCards).AsReadOnly();

            RefreshResults =
                new List<DeckRefreshResult>(
                    refreshResults).AsReadOnly();
        }
    }
}