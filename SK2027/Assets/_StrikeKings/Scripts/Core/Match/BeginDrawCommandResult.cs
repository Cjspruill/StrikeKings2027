namespace StrikeKings.Core
{
    public sealed class BeginDrawCommandResult
    {
        public int PlayerId { get; }

        public MatchCommandOutcome Outcome { get; }

        public BeginDrawPhaseResult PhaseResult { get; }

        public VictoryResolutionResult VictoryResult { get; }

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed ||
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool IsMatchCompleted =>
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool DrawRecorded =>
            PhaseResult?.DrawRecorded ?? false;

        public bool PhaseAdvanced =>
            PhaseResult?.PhaseAdvanced ?? false;

        internal BeginDrawCommandResult(
            int playerId,
            MatchCommandOutcome outcome,
            BeginDrawPhaseResult phaseResult = null,
            VictoryResolutionResult victoryResult = null)
        {
            PlayerId = playerId;
            Outcome = outcome;
            PhaseResult = phaseResult;
            VictoryResult = victoryResult;
        }
    }
}