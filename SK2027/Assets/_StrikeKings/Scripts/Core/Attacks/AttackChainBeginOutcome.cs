namespace StrikeKings.Core
{
    public enum AttackChainBeginOutcome
    {
        None = 0,
        InvalidSession = 1,
        InvalidState = 2,
        AwaitingContact = 3,
        Interrupted = 4,
        CleanupFailed = 5
    }
}