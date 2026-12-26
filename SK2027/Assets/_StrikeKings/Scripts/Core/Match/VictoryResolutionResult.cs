namespace StrikeKings.Core
{
    public sealed class VictoryResolutionResult
    {
        public VictoryResolutionOutcome Outcome
        {
            get;
        }

        public int? WinnerId { get; }

        public int? LosingPlayerId { get; }

        public VictoryReason Reason { get; }

        public bool Success =>
            Outcome ==
                VictoryResolutionOutcome.Completed;

        internal VictoryResolutionResult(
            VictoryResolutionOutcome outcome,
            int? winnerId = null,
            int? losingPlayerId = null,
            VictoryReason reason = VictoryReason.None)
        {
            Outcome = outcome;
            WinnerId = winnerId;
            LosingPlayerId = losingPlayerId;
            Reason = reason;
        }
    }
}