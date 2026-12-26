namespace StrikeKings.Core
{
    public sealed class ResourceVictoryCommandResult
    {
        public int? AffectedPlayerId { get; }

        public MatchCommandOutcome Outcome { get; }

        public ResourceTransactionResult? TransactionResult { get; }

        public VictoryResolutionResult VictoryResult { get; }

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed ||
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool IsMatchCompleted =>
            Outcome == MatchCommandOutcome.MatchCompleted;

        internal ResourceVictoryCommandResult(
            int? affectedPlayerId,
            MatchCommandOutcome outcome,
            ResourceTransactionResult? transactionResult = null,
            VictoryResolutionResult victoryResult = null)
        {
            AffectedPlayerId = affectedPlayerId;
            Outcome = outcome;
            TransactionResult = transactionResult;
            VictoryResult = victoryResult;
        }
    }
}