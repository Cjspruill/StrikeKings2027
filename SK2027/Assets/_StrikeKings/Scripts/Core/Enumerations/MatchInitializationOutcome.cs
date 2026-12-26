namespace StrikeKings.Core
{
    public enum MatchInitializationOutcome
    {
        InvalidContext = 0,
        Initialized = 1,
        InitializationInProgress = 2,
        InvalidStartingState = 3,
        InvalidCatalog = 4,
        DeckInitializationFailed = 5,
        StartingHandInitializationFailed = 6,
        ActivationRejected = 7,
        InitializationInterrupted = 8
    }
}