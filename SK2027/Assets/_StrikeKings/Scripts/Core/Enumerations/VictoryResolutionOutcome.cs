namespace StrikeKings.Core
{
    public enum VictoryResolutionOutcome
    {
        InvalidContext = 0,
        Completed = 1,
        NoVictory = 2,
        InvalidEvidence = 3,
        ResolutionInProgress = 4,
        ResolutionCleanupRequired = 5,
        StateRejected = 6
    }
}