namespace StrikeKings.Core
{
    public readonly struct AttackAttemptStartResult
    {
        public AttackAttemptStartOutcome Outcome { get; }

        public AttackAttemptExecution Execution { get; }

        public AttackCostAuthorization? CostAuthorization { get; }

        public ResourceTransactionResult? CostTransaction { get; }

        public bool Success =>
            Outcome == AttackAttemptStartOutcome.Started;

        internal AttackAttemptStartResult(
            AttackAttemptStartOutcome outcome,
            AttackAttemptExecution execution = null,
            AttackCostTransactionResolver costResolver = null)
        {
            Outcome = outcome;
            Execution = execution;
            CostAuthorization = costResolver?.Authorization;
            CostTransaction = costResolver?.Transaction;
        }
    }
}