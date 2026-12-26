namespace StrikeKings.Core
{
    public sealed class CleanupExchangeCommandResult
    {
        public int PlayerId { get; }

        public int? SelectedInstanceId { get; }

        public MatchCommandOutcome Outcome { get; }

        public CleanupExchangePhaseResult PhaseResult { get; }

        public VictoryResolutionResult VictoryResult { get; }

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed ||
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool IsMatchCompleted =>
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool ExchangeRecorded =>
            PhaseResult?.ExchangeRecorded ?? false;

        internal CleanupExchangeCommandResult(
            int playerId,
            int? selectedInstanceId,
            MatchCommandOutcome outcome,
            CleanupExchangePhaseResult phaseResult = null,
            VictoryResolutionResult victoryResult = null)
        {
            PlayerId = playerId;
            SelectedInstanceId = selectedInstanceId;
            Outcome = outcome;
            PhaseResult = phaseResult;
            VictoryResult = victoryResult;
        }
    }
}