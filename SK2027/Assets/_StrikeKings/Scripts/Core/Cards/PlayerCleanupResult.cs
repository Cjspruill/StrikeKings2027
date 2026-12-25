using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class PlayerCleanupResult
    {
        public int OwnerId { get; }

        public int TurnNumber { get; }

        public PlayerCardOperationOutcome Outcome
        {
            get;
        }

        public HandCleanupResult CleanupResult
        {
            get;
        }

        public int HandCountBefore { get; }

        public int HandCountAfter { get; }

        public int HandLimit { get; }

        public int RequiredDiscardCount =>
            Math.Max(0, HandCountBefore - HandLimit);

        public int RemainingExcessCount =>
            Math.Max(0, HandCountAfter - HandLimit);

        public int DiscardedCount =>
            CleanupResult?.DiscardedCount ?? 0;

        public IReadOnlyList<CardInstance> DiscardedCards =>
            CleanupResult?.DiscardedCards ??
            Array.Empty<CardInstance>();

        public bool Success =>
            Outcome ==
            PlayerCardOperationOutcome.Completed;

        public bool IsComplete =>
            Success && RemainingExcessCount == 0;

        public bool RequiredDiscard =>
            RequiredDiscardCount > 0;

        internal PlayerCleanupResult(
            int ownerId,
            int turnNumber,
            PlayerCardOperationOutcome outcome,
            int handCountBefore,
            int handCountAfter,
            int handLimit,
            HandCleanupResult cleanupResult = null)
        {
            if (ownerId < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));

            if (turnNumber < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));

            if (handCountBefore < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(handCountBefore));

            if (handCountAfter < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(handCountAfter));

            if (handLimit < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(handLimit));

            OwnerId = ownerId;
            TurnNumber = turnNumber;
            Outcome = outcome;
            HandCountBefore = handCountBefore;
            HandCountAfter = handCountAfter;
            HandLimit = handLimit;
            CleanupResult = cleanupResult;
        }
    }
}