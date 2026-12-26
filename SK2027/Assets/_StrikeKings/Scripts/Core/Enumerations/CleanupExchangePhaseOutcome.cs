namespace StrikeKings.Core
{
    public enum CleanupExchangePhaseOutcome
    {
        InvalidContext = 0,
        Completed = 1,
        Declined = 2,
        Skipped = 3,
        AlreadyResolved = 4,
        InvalidCardSelection = 5,
        ResolutionRejected = 6,
        TransactionRejected = 7,
        PlayerDefeated = 8,
        ExchangeRejected = 9
    }
}