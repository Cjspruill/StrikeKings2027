namespace StrikeKings.Core
{
    public enum MatchCommandOutcome
    {
        InvalidContext = 0,
        Completed = 1,
        MatchCompleted = 2,
        CommandInProgress = 3,
        ResolutionInProgress = 4,
        PhaseRejected = 5,
        VictoryResolutionRejected = 6,
        PendingVictory = 7,
        PendingReaction = 8,
        ReactionAuthorityRequired = 9
    }
}
