namespace StrikeKings.Core
{
    public sealed class NowOrNeverCommandResult
    {
        public int? PlayerId { get; }

        public MatchCommandOutcome Outcome { get; }

        public NowOrNeverVictoryEvidence Evidence { get; }

        public VictoryResolutionResult VictoryResult { get; }

        public MatchPhase PhaseBefore { get; }

        public MatchPhase PhaseAfter { get; }

        public NowOrNeverCommitment Commitment { get; }

        public NowOrNeverCommitmentResult?
            CommitmentResult
        {
            get;
        }

        public NowOrNeverExecutionResult?
            ExecutionResult
        {
            get;
        }

        public NowOrNeverFinalizationResult?
            FinalizationResult
        {
            get;
        }

        public NowOrNeverExecution Execution { get; }

        public NowOrNeverFinalization Finalization { get; }

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed ||
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool IsMatchCompleted =>
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool WasCommitted =>
            Commitment != null;

        public bool WasExecuted =>
            Execution != null;

        public bool WasFinalized =>
            Finalization != null;

        public bool WasAborted =>
            Finalization != null &&
            Finalization.WasAborted;

        public bool FailedAttemptCompleted =>
            Outcome == MatchCommandOutcome.Completed &&
            VictoryResult != null &&
            VictoryResult.Outcome ==
                VictoryResolutionOutcome.NoVictory &&
            PhaseBefore == MatchPhase.Attack &&
            PhaseAfter == MatchPhase.Cleanup;

        public bool AbortedAttemptCompleted =>
            Outcome == MatchCommandOutcome.Completed &&
            WasAborted &&
            PhaseBefore == MatchPhase.Attack &&
            PhaseAfter == MatchPhase.Cleanup;

        internal NowOrNeverCommandResult(
            int? playerId,
            MatchCommandOutcome outcome,
            MatchPhase phaseBefore,
            MatchPhase phaseAfter,
            NowOrNeverVictoryEvidence evidence = null,
            VictoryResolutionResult victoryResult = null,
            NowOrNeverCommitment commitment = null,
            NowOrNeverCommitmentResult?
                commitmentResult = null,
            NowOrNeverExecutionResult?
                executionResult = null,
            NowOrNeverFinalizationResult?
                finalizationResult = null,
            NowOrNeverFinalization finalization = null)
        {
            PlayerId = playerId;
            Outcome = outcome;

            PhaseBefore = phaseBefore;
            PhaseAfter = phaseAfter;

            Evidence = evidence;
            VictoryResult = victoryResult;

            CommitmentResult = commitmentResult;
            ExecutionResult = executionResult;
            FinalizationResult = finalizationResult;

            Finalization =
                finalization ??
                finalizationResult?.Finalization;

            Commitment =
                commitment ??
                commitmentResult?.Commitment ??
                Finalization?.Commitment;

            Execution =
                executionResult?.Execution ??
                Finalization?.Execution ??
                Commitment?.Execution;
        }
    }
}