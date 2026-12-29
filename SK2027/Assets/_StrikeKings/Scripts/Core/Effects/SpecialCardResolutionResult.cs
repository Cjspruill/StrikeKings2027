namespace StrikeKings.Core
{
    public enum SpecialCardResolutionOutcome
    {
        None = 0,
        ResolutionInProgress,
        InvalidEffectDefinition,
        CommitmentRejected,
        FinalizationRejected,
        FinalizedWithoutSuccessfulEffect,
        Resolved
    }

    public readonly struct SpecialCardResolutionResult
    {
        public SpecialCardResolutionOutcome Outcome
        {
            get;
        }

        public SpecialCardCommitmentResult? CommitmentResult
        {
            get;
        }

        public SpecialCardExecutionResult? ExecutionResult
        {
            get;
        }

        public SpecialCardFinalizationResult? FinalizationResult
        {
            get;
        }

        public SpecialCardCommitment Commitment =>
            CommitmentResult.HasValue
                ? CommitmentResult.Value.Commitment
                : null;

        public bool Success =>
            Outcome ==
                SpecialCardResolutionOutcome.Resolved;

        public bool WasCommitted =>
            CommitmentResult.HasValue &&
            CommitmentResult.Value.Success;

        public bool WasFinalized =>
            FinalizationResult.HasValue &&
            FinalizationResult.Value.Success;

        public bool HasCommittedActivation =>
            ExecutionResult.HasValue &&
            ExecutionResult.Value.HasCommittedActivation;

        public bool RequiresDeckExhaustionVictory =>
            WasFinalized &&
            FinalizationResult.Value
                .RequiresDeckExhaustionVictory;

        internal SpecialCardResolutionResult(
            SpecialCardResolutionOutcome outcome,
            SpecialCardCommitmentResult? commitmentResult = null,
            SpecialCardExecutionResult? executionResult = null,
            SpecialCardFinalizationResult? finalizationResult = null)
        {
            Outcome = outcome;
            CommitmentResult = commitmentResult;
            ExecutionResult = executionResult;
            FinalizationResult = finalizationResult;
        }
    }
}