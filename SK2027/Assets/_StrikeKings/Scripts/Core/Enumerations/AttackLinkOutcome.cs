namespace StrikeKings.Core
{
    public enum AttackLinkOutcome
    {
        NoPendingAttempt = 0,
        FirstAttempt = 1,
        ChainUnavailable = 2,
        Stunned = 3,
        TierMismatch = 4,
        StandardLink = 5,
        BurnOutLink = 6
    }
}