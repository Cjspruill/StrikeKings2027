namespace StrikeKings.Core
{
    public enum BeginDrawPhaseOutcome
    {
        InvalidContext = 0,
        Completed = 1,
        TurnInitializationRejected = 2,
        DrawAlreadyResolved = 3,
        ResolutionRejected = 4,
        DrawRejected = 5,
        PlayerDefeated = 6,
        PhaseTransitionRejected = 7
    }
}