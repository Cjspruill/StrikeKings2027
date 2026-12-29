namespace StrikeKings.Core
{
    // P01 — Human and AI controllers consume the same participant-scoped
    // data and return the same immutable P06 command. The trusted match
    // host, not the controller implementation, submits through P07.
    // A null return means no decision yet (e.g. waiting for human input).
    // Implementations must not block the game loop or mutate gameplay.
    internal interface IPlayerController
    {
        int PlayerId { get; }

        GameCommand SelectCommand(PlayerDecisionSnapshot decision);
    }
}
