namespace StrikeKings.Core
{
    public readonly struct AttackAttemptPreparationResult
    {
        private sealed class ExecutionPermit
        {
            public bool Claimed;
        }

        private readonly ExecutionPermit executionPermit;

        public AttackAttemptPreparationOutcome Outcome { get; }

        public AttackAttemptValidationResult Validation { get; }

        public AttackContext Context { get; }

        public int? ClosedChainId { get; }

        public bool Success =>
            Outcome == AttackAttemptPreparationOutcome.Prepared;

        public bool ClosedPreviousChain =>
            ClosedChainId.HasValue;

        internal AttackAttemptPreparationResult(
            AttackAttemptPreparationOutcome outcome,
            AttackAttemptValidationResult validation,
            AttackContext context = null,
            int? closedChainId = null)
        {
            Outcome = outcome;
            Validation = validation;
            Context = context;
            ClosedChainId = closedChainId;

            executionPermit =
                outcome == AttackAttemptPreparationOutcome.Prepared &&
                context != null
                    ? new ExecutionPermit()
                    : null;
        }

        internal bool TryClaimExecution()
        {
            if (!Success ||
                executionPermit == null ||
                executionPermit.Claimed)
            {
                return false;
            }

            executionPermit.Claimed = true;

            return true;
        }
    }
}