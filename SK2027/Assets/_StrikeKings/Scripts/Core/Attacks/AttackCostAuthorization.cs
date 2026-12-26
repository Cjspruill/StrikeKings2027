namespace StrikeKings.Core
{
    public readonly struct AttackCostAuthorization
    {
        public AttackEnergyCostEvaluation Cost { get; }

        public AttackCostAuthorizationOutcome Outcome { get; }

        public bool PreservesEnergyOnMiss { get; }

        public bool IsAuthorized =>
            Outcome ==
                AttackCostAuthorizationOutcome.AuthorizedBeforeAccuracy ||
            Outcome ==
                AttackCostAuthorizationOutcome.AuthorizedDeferred;

        public bool RequiresPaymentBeforeAccuracy =>
            Outcome ==
                AttackCostAuthorizationOutcome.AuthorizedBeforeAccuracy;

        public bool RequiresDeferredPayment =>
            Outcome ==
                AttackCostAuthorizationOutcome.AuthorizedDeferred;

        public int? AuthorizedCost =>
            IsAuthorized
                ? Cost.AffordableCost
                : null;

        internal AttackCostAuthorization(
            AttackEnergyCostEvaluation cost,
            AttackCostAuthorizationOutcome outcome,
            bool preservesEnergyOnMiss)
        {
            Cost = cost;
            Outcome = outcome;
            PreservesEnergyOnMiss = preservesEnergyOnMiss;
        }
    }
}