namespace StrikeKings.Core
{
    // Participant intent only. Resolution, recovery and clock advancement
    // remain internal authority operations, not player commands.
    public enum GameCommandType
    {
        None = 0,
        BeginDraw = 1,
        PlaceEnergy = 2,
        RetrieveDiscardedEnergy = 3,
        CompleteEnergyPhase = 4,
        DeclareAttackSequence = 5,
        PlayNowOrNever = 6,
        CompleteAttackPhase = 7,
        ResolveCleanupExchange = 8,
        ResolveMandatoryCleanup = 9,
        CompleteEndPhase = 10,
        ConfirmReactionReadiness = 11,
        ClaimReaction = 12,
        SelectReactionChoice = 13,
        DeclineReaction = 14
    }
}
