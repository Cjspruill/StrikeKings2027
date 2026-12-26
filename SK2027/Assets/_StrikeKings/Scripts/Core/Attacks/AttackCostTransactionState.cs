namespace StrikeKings.Core
{
    public enum AttackCostTransactionState
    {
        NotStarted = 0,
        Resolving = 1,
        Rejected = 2,
        AwaitingContact = 3,
        Completed = 4,
        Failed = 5
    }
}