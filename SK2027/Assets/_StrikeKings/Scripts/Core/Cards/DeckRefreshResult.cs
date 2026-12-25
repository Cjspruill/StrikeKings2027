namespace StrikeKings.Core
{
    public sealed class DeckRefreshResult
    {
        public DeckRefreshEvaluation Evaluation { get; }

        public DeckRefreshOutcome Outcome { get; }

        public ResourceTransactionResult?
            ResourceResult
        { get; }

        public int RecycledCardCount { get; }

        public bool WasRefreshed =>
            Outcome == DeckRefreshOutcome.Refreshed;

        public bool IsDefeated =>
            Outcome == DeckRefreshOutcome.PlayerDefeated;

        public bool TransactionRejected =>
            Outcome ==
            DeckRefreshOutcome.TransactionRejected;

        public bool CostApplied =>
            ResourceResult.HasValue &&
            ResourceResult.Value.Success;

        public int EnergySpent =>
            ResourceResult.HasValue
                ? ResourceResult.Value.EnergySpent
                : 0;

        public int DurabilityLost =>
            ResourceResult.HasValue
                ? ResourceResult.Value.DurabilityLost
                : 0;

        internal DeckRefreshResult(
            DeckRefreshEvaluation evaluation,
            DeckRefreshOutcome outcome,
            ResourceTransactionResult? resourceResult = null,
            int recycledCardCount = 0)
        {
            Evaluation = evaluation;
            Outcome = outcome;
            ResourceResult = resourceResult;
            RecycledCardCount = recycledCardCount;
        }
    }
}