namespace StrikeKings.Core
{
    public sealed class MandatoryCleanupPhaseResult
    {
        public int PlayerId { get; }

        public int TurnNumber { get; }

        public MandatoryCleanupPhaseOutcome Outcome
        {
            get;
        }

        public PlayerCleanupResult CleanupResult
        {
            get;
        }

        public bool CleanupRecorded { get; }

        public bool Success =>
            Outcome ==
                MandatoryCleanupPhaseOutcome.Completed;

        public bool PhaseAdvanced =>
            Success;

        internal MandatoryCleanupPhaseResult(
            int playerId,
            int turnNumber,
            MandatoryCleanupPhaseOutcome outcome,
            PlayerCleanupResult cleanupResult = null,
            bool cleanupRecorded = false)
        {
            PlayerId = playerId;
            TurnNumber = turnNumber;
            Outcome = outcome;
            CleanupResult = cleanupResult;
            CleanupRecorded = cleanupRecorded;
        }
    }
}