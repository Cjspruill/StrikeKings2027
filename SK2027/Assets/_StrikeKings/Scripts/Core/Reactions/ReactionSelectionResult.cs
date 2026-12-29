namespace StrikeKings.Core
{
    internal readonly struct ReactionSelectionResult
    {
        public ReactionSelectionOutcome Outcome { get; }

        public int WindowId { get; }

        public ReactionChoice? Choice { get; }

        public SpecialCardCommitment Commitment { get; }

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

        public SpecialCardFinalization Finalization { get; }

        public ResourceVictoryCommandResult VictoryResult
        {
            get;
        }

        public bool WindowContinues { get; }

        public bool Success =>
            Outcome == ReactionSelectionOutcome.Resolved;

        public bool WasCommitted =>
            Commitment != null;

        public bool WasFinalized =>
            Finalization != null;

        public bool RequiresDeckExhaustionVictory =>
            Finalization != null &&
            Finalization.RequiresDeckExhaustionVictory;

        public bool IsMatchCompleted =>
            VictoryResult != null &&
            VictoryResult.IsMatchCompleted;

        internal ReactionSelectionResult(
            ReactionSelectionOutcome outcome,
            int windowId,
            ReactionChoice? choice = null,
            SpecialCardCommitment commitment = null,
            SpecialCardCommitmentResult? commitmentResult = null,
            SpecialCardExecutionResult? executionResult = null,
            SpecialCardFinalizationResult? finalizationResult = null,
            SpecialCardFinalization finalization = null,
            ResourceVictoryCommandResult victoryResult = null,
            bool windowContinues = false)
        {
            Outcome = outcome;
            WindowId = windowId;
            Choice = choice;

            Commitment = commitment;
            CommitmentResult = commitmentResult;
            ExecutionResult = executionResult;
            FinalizationResult = finalizationResult;
            Finalization = finalization;
            VictoryResult = victoryResult;
            WindowContinues = windowContinues;
        }
    }
}