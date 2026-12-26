namespace StrikeKings.Core
{
    public sealed class MatchAbortCommandResult
    {
        public MatchCommandOutcome Outcome { get; }

        public MatchStatus StatusBefore { get; }

        public MatchStatus StatusAfter { get; }

        public MatchPhase PhaseBefore { get; }

        public MatchPhase PhaseAfter { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed &&
            StatusAfter == MatchStatus.Aborted;

        internal MatchAbortCommandResult(
            MatchCommandOutcome outcome,
            MatchStatus statusBefore,
            MatchStatus statusAfter,
            MatchPhase phaseBefore,
            MatchPhase phaseAfter,
            int turnNumber,
            int roundNumber)
        {
            Outcome = outcome;

            StatusBefore = statusBefore;
            StatusAfter = statusAfter;

            PhaseBefore = phaseBefore;
            PhaseAfter = phaseAfter;

            TurnNumber = turnNumber;
            RoundNumber = roundNumber;
        }
    }
}