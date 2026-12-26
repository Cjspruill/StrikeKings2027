namespace StrikeKings.Core
{
    public readonly struct AttackAttemptFinalizationResult
    {
        public AttackAttemptFinalizationOutcome Outcome { get; }

        public AttackResult Attack { get; }

        public AttackSequenceStatus SequenceStatus { get; }

        public int ResolvedAttemptCount { get; }

        public int RemainingAttemptCount { get; }

        public int? ClosedChainId { get; }

        public bool Success =>
            Outcome == AttackAttemptFinalizationOutcome.Finalized;

        public bool ClosedChain =>
            ClosedChainId.HasValue;

        public bool DefenderDefeated =>
            Attack?.DefenderDefeated ?? false;

        public bool RequiresSequenceTermination =>
            Success &&
            DefenderDefeated &&
            RemainingAttemptCount > 0;

        public bool SequenceCompleted =>
            Success &&
            SequenceStatus == AttackSequenceStatus.Completed;

        public bool CanContinue =>
            Success &&
            !DefenderDefeated &&
            SequenceStatus == AttackSequenceStatus.Active &&
            RemainingAttemptCount > 0;

        internal AttackAttemptFinalizationResult(
            AttackAttemptFinalizationOutcome outcome,
            AttackResult attack,
            AttackSequenceStatus sequenceStatus,
            int resolvedAttemptCount,
            int remainingAttemptCount,
            int? closedChainId = null)
        {
            Outcome = outcome;
            Attack = attack;
            SequenceStatus = sequenceStatus;
            ResolvedAttemptCount = resolvedAttemptCount;
            RemainingAttemptCount = remainingAttemptCount;
            ClosedChainId = closedChainId;
        }
    }
}