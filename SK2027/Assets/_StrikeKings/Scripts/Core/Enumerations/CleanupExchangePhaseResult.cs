namespace StrikeKings.Core
{
    public sealed class CleanupExchangePhaseResult
    {
        public int PlayerId { get; }

        public int TurnNumber { get; }

        public int? SelectedInstanceId { get; }

        public CleanupExchangePhaseOutcome Outcome
        {
            get;
        }

        public CleanupExchangeResult ExchangeResult
        {
            get;
        }

        public bool ExchangeRecorded { get; }

        public bool Success =>
            Outcome ==
                CleanupExchangePhaseOutcome.Completed ||

            Outcome ==
                CleanupExchangePhaseOutcome.Declined ||

            Outcome ==
                CleanupExchangePhaseOutcome.Skipped;

        public bool IsDefeated =>
            Outcome ==
                CleanupExchangePhaseOutcome.PlayerDefeated;

        internal CleanupExchangePhaseResult(
            int playerId,
            int turnNumber,
            int? selectedInstanceId,
            CleanupExchangePhaseOutcome outcome,
            CleanupExchangeResult exchangeResult = null,
            bool exchangeRecorded = false)
        {
            PlayerId = playerId;
            TurnNumber = turnNumber;
            SelectedInstanceId = selectedInstanceId;
            Outcome = outcome;
            ExchangeResult = exchangeResult;
            ExchangeRecorded = exchangeRecorded;
        }
    }
}