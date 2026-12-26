namespace StrikeKings.Core
{
    public sealed class EnergyPlacementCommandResult
    {
        public int PlayerId { get; }

        public int InstanceId { get; }

        public MatchCommandOutcome Outcome { get; }

        public EnergyPlacementPhaseResult PhaseResult { get; }

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed;

        internal EnergyPlacementCommandResult(
            int playerId,
            int instanceId,
            MatchCommandOutcome outcome,
            EnergyPlacementPhaseResult phaseResult = null)
        {
            PlayerId = playerId;
            InstanceId = instanceId;
            Outcome = outcome;
            PhaseResult = phaseResult;
        }
    }
}