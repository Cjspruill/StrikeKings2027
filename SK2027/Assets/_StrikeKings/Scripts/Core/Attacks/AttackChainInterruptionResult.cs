namespace StrikeKings.Core
{
    public enum AttackChainInterruptionOutcome
    {
        None = 0,
        InvalidSession,
        InvalidState,
        CleanupFailed,
        Interrupted
    }

    public readonly struct AttackChainInterruptionResult
    {
        public AttackChainInterruptionOutcome Outcome { get; }

        public AttackSequenceCleanupResult? Cleanup { get; }

        public AttackSequenceResolutionResult SequenceResult { get; }

        public bool Success =>
            Outcome == AttackChainInterruptionOutcome.Interrupted;

        internal AttackChainInterruptionResult(
            AttackChainInterruptionOutcome outcome,
            AttackSequenceCleanupResult? cleanup = null,
            AttackSequenceResolutionResult sequenceResult = null)
        {
            Outcome = outcome;
            Cleanup = cleanup;
            SequenceResult = sequenceResult;
        }
    }
}