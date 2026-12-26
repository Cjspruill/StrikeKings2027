namespace StrikeKings.Core
{
    public sealed class BeginDrawPhaseResult
    {
        public int PlayerId { get; }

        public int TurnNumber { get; }

        public BeginDrawPhaseOutcome Outcome { get; }

        public TurnDrawResult DrawResult { get; }

        public bool DrawRecorded { get; }

        public bool Success =>
            Outcome == BeginDrawPhaseOutcome.Completed;

        public bool PhaseAdvanced =>
            Success;

        public bool IsDefeated =>
            Outcome == BeginDrawPhaseOutcome.PlayerDefeated;

        internal BeginDrawPhaseResult(
            int playerId,
            int turnNumber,
            BeginDrawPhaseOutcome outcome,
            TurnDrawResult drawResult = null,
            bool drawRecorded = false)
        {
            PlayerId = playerId;
            TurnNumber = turnNumber;
            Outcome = outcome;
            DrawResult = drawResult;
            DrawRecorded = drawRecorded;
        }
    }
}