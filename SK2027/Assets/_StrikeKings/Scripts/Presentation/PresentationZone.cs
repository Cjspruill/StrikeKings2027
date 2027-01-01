namespace StrikeKings.Presentation
{
    // Z01-Z13 identify view roles, not authoritative card lifecycle locations.
    // Player/opponent roles are relative to the currently authorized viewer.
    public enum PresentationZone
    {
        None = 0,
        PlayerHand = 1,
        OpponentHand = 2,
        PlayerFighter = 3,
        OpponentFighter = 4,
        DeckAndDiscard = 5,
        CentralBoard = 6,
        Dice = 7,
        ActiveEffects = 8,
        Reaction = 9,
        MatchInformation = 10,
        MatchHistory = 11,
        ActionControls = 12,
        Energy = 13
    }

    // Visual hints only: never a source of gameplay eligibility.
    // Default-initialized views must be non-interactive.
    public enum PresentationInteractionState
    {
        Unavailable = 0,
        Default = 1,
        Selectable = 2,
        Selected = 3,
        Resolving = 4,
        Reaction = 5
    }
}
