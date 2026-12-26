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

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed ||
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool IsMatchCompleted =>
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool FailedAttemptCompleted =>
            Outcome == MatchCommandOutcome.Completed &&
            VictoryResult != null &&
            VictoryResult.Outcome ==
                VictoryResolutionOutcome.NoVictory &&
            PhaseBefore == MatchPhase.Attack &&
            PhaseAfter == MatchPhase.Cleanup;

        internal NowOrNeverCommandResult(
            int? playerId,
            MatchCommandOutcome outcome,
            MatchPhase phaseBefore,
            MatchPhase phaseAfter,
            NowOrNeverVictoryEvidence evidence = null,
            VictoryResolutionResult victoryResult = null)
        {
            PlayerId = playerId;
            Outcome = outcome;

            PhaseBefore = phaseBefore;
            PhaseAfter = phaseAfter;

            Evidence = evidence;
            VictoryResult = victoryResult;
        }
    }
}