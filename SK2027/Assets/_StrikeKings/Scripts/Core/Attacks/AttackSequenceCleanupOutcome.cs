namespace StrikeKings.Core
{
    public enum AttackSequenceCleanupOutcome
    {
        None = 0,
        InvalidMatchContext = 1,
        StaleSequence = 2,
        InvalidTerminationReason = 3,
        InvalidUnresolvedCard = 4,
        UnexpectedUnresolvedCards = 5,
        TransferRejected = 6,
        ResolutionReleaseRejected = 7,
        Cleaned = 8
    }
}