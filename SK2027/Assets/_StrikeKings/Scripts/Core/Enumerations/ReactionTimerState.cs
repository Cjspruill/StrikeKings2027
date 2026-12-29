namespace StrikeKings.Core
{
    public enum ReactionTimerState
    {
        AwaitingReadiness = 0,
        Running = 1,
        Claimed = 2,
        Expired = 3,
        Cancelled = 4
    }
}