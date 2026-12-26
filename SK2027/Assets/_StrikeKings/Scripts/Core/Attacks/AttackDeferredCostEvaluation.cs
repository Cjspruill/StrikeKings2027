namespace StrikeKings.Core
{
    public readonly struct AttackDeferredCostEvaluation
    {
        public AttackCostAuthorization Authorization { get; }

        public AttackContactType ContactType { get; }

        public AttackDeferredCostOutcome Outcome { get; }

        public bool IsValid =>
            Outcome == AttackDeferredCostOutcome.Spend ||
            Outcome == AttackDeferredCostOutcome.Preserve;

        public bool ShouldSpend =>
            Outcome == AttackDeferredCostOutcome.Spend;

        public bool ShouldPreserve =>
            Outcome == AttackDeferredCostOutcome.Preserve;

        public int? AmountToSpend =>
            ShouldSpend
                ? Authorization.AuthorizedCost
                : ShouldPreserve
                    ? 0
                    : (int?)null;

        internal AttackDeferredCostEvaluation(
            AttackCostAuthorization authorization,
            AttackContactType contactType,
            AttackDeferredCostOutcome outcome)
        {
            Authorization = authorization;
            ContactType = contactType;
            Outcome = outcome;
        }
    }
}