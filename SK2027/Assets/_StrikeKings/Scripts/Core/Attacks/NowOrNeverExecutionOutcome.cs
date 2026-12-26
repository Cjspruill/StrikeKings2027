namespace StrikeKings.Core
{
    public enum NowOrNeverExecutionOutcome
    {
        None = 0,
        InvalidCommitment,
        InvalidState,
        ParticipantUnavailable,
        CardNotCommitted,
        OtherResolutionPending,
        InsufficientEnergy,
        TransferRejected,
        CostRejected,
        Executed
    }
}