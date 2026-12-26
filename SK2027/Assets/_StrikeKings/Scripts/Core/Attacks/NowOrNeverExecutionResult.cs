namespace StrikeKings.Core
{
    public readonly struct NowOrNeverExecutionResult
    {
        public NowOrNeverExecutionOutcome Outcome { get; }

        public NowOrNeverExecution Execution { get; }

        public ResourceTransactionResult? CostTransaction
        {
            get;
        }

        public bool Success =>
            Outcome == NowOrNeverExecutionOutcome.Executed;

        internal NowOrNeverExecutionResult(
            NowOrNeverExecutionOutcome outcome,
            NowOrNeverExecution execution = null,
            ResourceTransactionResult? costTransaction = null)
        {
            Outcome = outcome;
            Execution = execution;
            CostTransaction = costTransaction;
        }
    }
}