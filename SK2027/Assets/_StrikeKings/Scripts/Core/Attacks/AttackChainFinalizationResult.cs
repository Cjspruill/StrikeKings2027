namespace StrikeKings.Core
{
    public enum AttackChainFinalizationOutcome
    {
        None = 0,
        InvalidSession,
        InvalidState,
        FinalizationPending,
        FinalizationFailed,
        ReadyForNextAttempt,
        SequenceCompleted,
        SequenceInterrupted,
        CleanupFailed
    }

    public readonly struct AttackChainFinalizationResult
    {
        public AttackChainFinalizationOutcome Outcome { get; }

        public AttackAttemptFinalizationResult? Finalization { get; }

        public AttackSequenceCleanupResult? Cleanup { get; }

        public AttackResult Attack => Finalization?.Attack;

        public bool CanContinue =>
            Outcome ==
            AttackChainFinalizationOutcome.ReadyForNextAttempt;

        public bool SequenceCompleted =>
            Outcome ==
            AttackChainFinalizationOutcome.SequenceCompleted;

        public bool SequenceInterrupted =>
            Outcome ==
            AttackChainFinalizationOutcome.SequenceInterrupted;

        public bool SequenceEnded =>
            SequenceCompleted || SequenceInterrupted;

        public bool Success =>
            CanContinue || SequenceEnded;

        internal AttackChainFinalizationResult(
            AttackChainFinalizationOutcome outcome,
            AttackAttemptFinalizationResult? finalization = null,
            AttackSequenceCleanupResult? cleanup = null)
        {
            Outcome = outcome;
            Finalization = finalization;
            Cleanup = cleanup;
        }
    }
}