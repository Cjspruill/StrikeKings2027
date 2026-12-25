namespace StrikeKings.Core
{
    public sealed class DeckRefreshEvaluation
    {
        public DeckRefreshStatus Status { get; }

        public DeckRefreshCostType CostType { get; }

        public int CostAmount { get; }

        public bool WouldCauseDefeat { get; }

        public bool CanRefresh =>
            Status == DeckRefreshStatus.Eligible;

        internal DeckRefreshEvaluation(
            DeckRefreshStatus status,
            DeckRefreshCostType costType =
                DeckRefreshCostType.None,
            int costAmount = 0,
            bool wouldCauseDefeat = false)
        {
            Status = status;
            CostType = costType;
            CostAmount = costAmount;
            WouldCauseDefeat = wouldCauseDefeat;
        }
    }
}