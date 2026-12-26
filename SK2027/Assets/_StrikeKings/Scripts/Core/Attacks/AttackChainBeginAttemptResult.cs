namespace StrikeKings.Core
{
    public readonly struct AttackChainBeginAttemptResult
    {
        public AttackChainBeginOutcome Outcome { get; }

        public AttackAttemptPreparationResult? Preparation { get; }

        public AttackAttemptStartResult? Start { get; }

        public AttackSequenceCleanupResult? Cleanup { get; }

        public AttackAttemptExecution Execution =>
            Start?.Execution;

        public bool Success =>
            Outcome == AttackChainBeginOutcome.AwaitingContact;

        public bool SequenceInterrupted =>
            Outcome == AttackChainBeginOutcome.Interrupted;

        internal AttackChainBeginAttemptResult(
            AttackChainBeginOutcome outcome,
            AttackAttemptPreparationResult? preparation = null,
            AttackAttemptStartResult? start = null,
            AttackSequenceCleanupResult? cleanup = null)
        {
            Outcome = outcome;
            Preparation = preparation;
            Start = start;
            Cleanup = cleanup;
        }
    }
}