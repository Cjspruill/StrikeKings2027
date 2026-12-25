namespace StrikeKings.Core
{
    public enum PlayerDeckInitializationOutcome
    {
        Initialized = 0,
        PlayerDisposed = 1,
        PlayerDefeated = 2,
        PlayerAlreadyHasCards = 3,
        InsufficientInstanceIds = 4,
        RegistrationRejected = 5,
        InitializationInProgress = 6
    }
}