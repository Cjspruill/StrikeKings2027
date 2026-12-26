namespace StrikeKings.Core
{
    public readonly struct AttackChainContactResult
    {
        public AttackChainContactOutcome Outcome { get; }

        public AttackAttemptResolutionResult? Resolution { get; }

        public AttackSequenceCleanupResult? Cleanup { get; }

        public AttackResult Attack =>
            Resolution?.Result;

        public bool Success =>
            Outcome == AttackChainContactOutcome.AwaitingFinalization;

        public bool SequenceInterrupted =>
            Outcome == AttackChainContactOutcome.Interrupted;

        internal AttackChainContactResult(
            AttackChainContactOutcome outcome,
            AttackAttemptResolutionResult? resolution = null,
            AttackSequenceCleanupResult? cleanup = null)
        {
            Outcome = outcome;
            Resolution = resolution;
            Cleanup = cleanup;
        }
    }
}