namespace StrikeKings.Core
{
    public enum CommandProcessingOutcome
    {
        InvalidCommand = 0,
        Completed,
        MatchCompleted,
        PendingReaction,
        ResolutionPending,
        DispatchRejected,
        MatchUnavailable,
        CommandInProgress,
        InvalidParticipant,
        NotDecisionOwner,
        DuplicateCommand,
        StaleContext,
        IllegalAction,
        ClockOrSchedulerRejected
    }
}
