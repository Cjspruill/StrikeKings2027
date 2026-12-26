namespace StrikeKings.Core
{
    public sealed class MandatoryCleanupCommandResult
    {
        public int PlayerId { get; }

        public MatchCommandOutcome Outcome { get; }

        public MandatoryCleanupPhaseResult PhaseResult { get; }

        public MatchPhase PhaseBefore { get; }

        public MatchPhase PhaseAfter { get; }

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed;

        public bool PhaseAdvanced =>
            Success && PhaseBefore != PhaseAfter;

        internal MandatoryCleanupCommandResult(
            int playerId,
            MatchCommandOutcome outcome,
            MatchPhase phaseBefore,
            MatchPhase phaseAfter,
            MandatoryCleanupPhaseResult phaseResult = null)
        {
            PlayerId = playerId;
            Outcome = outcome;

            PhaseBefore = phaseBefore;
            PhaseAfter = phaseAfter;

            PhaseResult = phaseResult;
        }
    }
}