namespace StrikeKings.Core
{
    internal enum AutomaticResolutionOutcome
    {
        None = 0,
        AwaitingParticipantDecision,
        AwaitingReaction,
        Progressed,
        RetryRequired,
        MatchCompleted,
        MatchUnavailable,
        Busy,
        ClockRejected,
        IntegrityRecoveryRequired
    }

    internal enum AutomaticResolutionOperation
    {
        None = 0,
        BeginAttackAttempt,
        ResolveAttackContact,
        FinalizeAttackAttempt,
        CompleteAttackPhase,
        ResolveCleanedAttackVictory,
        RetrySpecialSelection,
        RetryBeginDrawVictory,
        RetryCleanupExchangeVictory,
        RetryResourceVictory,
        RetryNowOrNeverOutcome,
        RetryNowOrNeverCommitment,
        TimeoutBeginDraw,
        TimeoutCompleteEnergyPhase,
        TimeoutCompleteAttackPhase,
        TimeoutSkipCleanupExchange,
        TimeoutMandatoryCleanup,
        TimeoutCompleteEndPhase
    }
}

