namespace StrikeKings.Core
{
    public enum AttackAttemptFinalizationOutcome
    {
        None = 0,
        InvalidResult = 1,
        InvalidMatchContext = 2,
        StaleAttempt = 3,
        CardNotResolving = 4,
        OtherResolutionPending = 5,
        TransferRejected = 6,
        Finalized = 7
    }
}