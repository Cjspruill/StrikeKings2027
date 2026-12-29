namespace StrikeKings.Core
{
    public enum ReactionSelectionOutcome
    {
        InvalidContext = 0,
        ResolutionInProgress = 1,
        ValidationRejected = 2,
        CommitmentRejected = 3,
        Committed = 4,
        FinalizationPending = 5,
        VictoryPending = 6,
        Resolved = 7,
        FinalizedWithoutSuccessfulEffect = 8
    }
}