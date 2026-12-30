namespace StrikeKings.Core
{
    public sealed class AttackAttemptExecution
    {
        public AttackContext Context { get; }

        public AttackLinkEvaluation Link { get; }

        public AccuracyRollEvaluation Accuracy { get; }

        public bool TierSubstitutionAuthorized { get; }

        internal AttackCostTransactionResolver CostResolver { get; }

        public AttackCostAuthorization CostAuthorization =>
            CostResolver.Authorization;

        public ResourceTransactionResult? CostTransaction =>
            CostResolver.Transaction;

        public AttackCostTransactionState PaymentState =>
            CostResolver.State;

        public bool IsPaymentFinalized =>
            CostResolver.IsPaymentFinalized;

        internal bool CompletionClaimed { get; private set; }

        internal AttackAttemptExecution(
            AttackContext context,
            AttackLinkEvaluation link,
            AccuracyRollEvaluation accuracy,
            AttackCostTransactionResolver costResolver,
            bool tierSubstitutionAuthorized)
        {
            Context = context;
            Link = link;
            Accuracy = accuracy;
            CostResolver = costResolver;
            TierSubstitutionAuthorized =
                tierSubstitutionAuthorized;
        }

        internal bool TryClaimCompletion()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (CompletionClaimed)
                return false;

            CompletionClaimed = true;

            return true;
        }
    }
}
