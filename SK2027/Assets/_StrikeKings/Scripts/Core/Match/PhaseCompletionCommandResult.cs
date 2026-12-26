namespace StrikeKings.Core
{
    public sealed class PhaseCompletionCommandResult
    {
        public int PlayerId { get; }

        public MatchCommandOutcome Outcome { get; }

        public MatchPhase PhaseBefore { get; }

        public MatchPhase PhaseAfter { get; }

        public int TurnNumberBefore { get; }

        public int TurnNumberAfter { get; }

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed;

        public bool PhaseAdvanced =>
            Success && PhaseBefore != PhaseAfter;

        public bool TurnAdvanced =>
            Success && TurnNumberAfter > TurnNumberBefore;

        internal PhaseCompletionCommandResult(
            int playerId,
            MatchCommandOutcome outcome,
            MatchPhase phaseBefore,
            MatchPhase phaseAfter,
            int turnNumberBefore,
            int turnNumberAfter)
        {
            PlayerId = playerId;
            Outcome = outcome;

            PhaseBefore = phaseBefore;
            PhaseAfter = phaseAfter;

            TurnNumberBefore = turnNumberBefore;
            TurnNumberAfter = turnNumberAfter;
        }
    }
}