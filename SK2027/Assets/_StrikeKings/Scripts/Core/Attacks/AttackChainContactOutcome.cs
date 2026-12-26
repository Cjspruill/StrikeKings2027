namespace StrikeKings.Core
{
    public enum AttackChainContactOutcome
    {
        None = 0,
        InvalidSession = 1,
        InvalidState = 2,
        InvalidReaction = 3,
        AwaitingFinalization = 4,
        Interrupted = 5,
        CleanupFailed = 6
    }
}