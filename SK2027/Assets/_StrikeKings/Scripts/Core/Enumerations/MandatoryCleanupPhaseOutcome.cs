namespace StrikeKings.Core
{
    public enum MandatoryCleanupPhaseOutcome
    {
        InvalidContext = 0,
        Completed = 1,
        ExchangeIncomplete = 2,
        AlreadyResolved = 3,
        InvalidCardSelection = 4,
        ResolutionRejected = 5,
        TransactionRejected = 6,
        CleanupRejected = 7,
        PhaseTransitionRejected = 8
    }
}