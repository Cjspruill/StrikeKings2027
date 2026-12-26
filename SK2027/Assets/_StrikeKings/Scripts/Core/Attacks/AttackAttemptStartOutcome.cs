namespace StrikeKings.Core
{
    public enum AttackAttemptStartOutcome
    {
        None = 0,
        InvalidPreparation = 1,
        StalePreparation = 2,
        AlreadyStarted = 3,
        CostRejected = 4,
        TierSubstitutionRejected = 5,
        Started = 6
    }
}