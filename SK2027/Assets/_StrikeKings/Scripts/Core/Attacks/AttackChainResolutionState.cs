namespace StrikeKings.Core
{
    public enum AttackChainResolutionState
    {
        None = 0,
        Ready = 1,
        StartingAttempt = 2,
        AwaitingContact = 3,
        ResolvingContact = 4,
        AwaitingFinalization = 5,
        FinalizingAttempt = 6,
        CleaningUp = 7,
        Completed = 8,
        Interrupted = 9,
        Failed = 10
    }
}