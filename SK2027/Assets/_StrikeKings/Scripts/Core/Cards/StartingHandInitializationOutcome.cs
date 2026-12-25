namespace StrikeKings.Core
{
    public enum StartingHandInitializationOutcome
    {
        Initialized = 0,
        PlayerDisposed = 1,
        PlayerDefeated = 2,
        InvalidStartingState = 3,
        AlreadyInitialized = 4,
        TransactionRejected = 5,
        InitializationInProgress = 6
    }
}