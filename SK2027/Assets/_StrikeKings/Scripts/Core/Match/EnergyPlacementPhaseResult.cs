namespace StrikeKings.Core
{
    public sealed class EnergyPlacementPhaseResult
    {
        public int PlayerId { get; }

        public int TurnNumber { get; }

        public int CardInstanceId { get; }

        public EnergyPlacementPhaseOutcome Outcome { get; }

        public ResourceTransactionResult?
            TransactionResult
        {
            get;
        }

        public bool Success =>
            Outcome ==
                EnergyPlacementPhaseOutcome.Completed;

        public bool TransactionCommitted =>
            TransactionResult.HasValue &&
            TransactionResult.Value.Success;

        internal EnergyPlacementPhaseResult(
            int playerId,
            int turnNumber,
            int cardInstanceId,
            EnergyPlacementPhaseOutcome outcome,
            ResourceTransactionResult? transactionResult = null)
        {
            PlayerId = playerId;
            TurnNumber = turnNumber;
            CardInstanceId = cardInstanceId;
            Outcome = outcome;
            TransactionResult = transactionResult;
        }
    }
}