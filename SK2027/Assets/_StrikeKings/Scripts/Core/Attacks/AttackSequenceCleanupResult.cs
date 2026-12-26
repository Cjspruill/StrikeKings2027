using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public readonly struct AttackSequenceCleanupResult
    {
        private readonly IReadOnlyList<int> discardedCards;

        public AttackSequenceCleanupOutcome Outcome { get; }

        public AttackSequenceTerminationReason Reason { get; }

        public AttackSequenceStatus SequenceStatus { get; }

        public int ResolvedAttemptCount { get; }

        public int? ClosedChainId { get; }

        public IReadOnlyList<int> DiscardedCardInstanceIds =>
            discardedCards ?? Array.Empty<int>();

        public int DiscardedCardCount =>
            DiscardedCardInstanceIds.Count;

        public bool Success =>
            Outcome == AttackSequenceCleanupOutcome.Cleaned;

        public bool ResolutionReleased => Success;

        public bool WasInterrupted =>
            SequenceStatus == AttackSequenceStatus.Interrupted;

        internal AttackSequenceCleanupResult(
            AttackSequenceCleanupOutcome outcome,
            AttackSequenceTerminationReason reason,
            AttackSequenceStatus sequenceStatus,
            int resolvedAttemptCount,
            IReadOnlyList<int> discardedCards = null,
            int? closedChainId = null)
        {
            Outcome = outcome;
            Reason = reason;
            SequenceStatus = sequenceStatus;
            ResolvedAttemptCount = resolvedAttemptCount;
            ClosedChainId = closedChainId;

            this.discardedCards = discardedCards;
        }
    }
}