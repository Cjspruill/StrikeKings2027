namespace StrikeKings.Core
{
    public enum AttackDeferredCostOutcome
    {
        None = 0,
        NotAuthorized = 1,
        NotDeferred = 2,
        InvalidContact = 3,
        Spend = 4,
        Preserve = 5
    }
}