namespace StrikeKings.Core
{
    public enum AttackSequenceCommitmentOutcome
    {
        None = 0,
        ValidationRejected = 1,
        ResolutionRejected = 2,
        TransferRejected = 3,
        Committed = 4
    }
}