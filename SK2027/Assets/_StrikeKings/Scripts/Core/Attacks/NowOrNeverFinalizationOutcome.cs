namespace StrikeKings.Core
{
    public enum NowOrNeverFinalizationOutcome
    {
        None = 0,
        InvalidCommitment,
        InvalidState,
        InvalidCardZone,
        OtherResolutionPending,
        TransferRejected,
        ResolutionReleaseRejected,
        Finalized,
        FinalizedWithoutExecution
    }
}