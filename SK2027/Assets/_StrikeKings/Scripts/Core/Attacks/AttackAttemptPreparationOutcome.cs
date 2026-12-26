namespace StrikeKings.Core
{
    public enum AttackAttemptPreparationOutcome
    {
        None = 0,
        ValidationRejected = 1,
        CommitmentNotRecorded = 2,
        ResolvingCardPending = 3,
        TransferRejected = 4,
        Prepared = 5
    }
}