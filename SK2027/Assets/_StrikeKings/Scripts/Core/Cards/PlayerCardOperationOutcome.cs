namespace StrikeKings.Core
{
    public enum PlayerCardOperationOutcome
    {
        Completed = 0,
        PlayerDisposed = 1,
        PlayerDefeated = 2,
        PlayerNotInitialized = 3,
        OperationInProgress = 4,
        CardsUnavailable = 5,
        TransactionRejected = 6,
        AlreadyResolved = 7,
        AbilityUnavailable = 8,
        InvalidCardSelection = 9,
        Cancelled = 10,
        Skipped = 11,

        PrerequisiteNotMet = 12
    }
}