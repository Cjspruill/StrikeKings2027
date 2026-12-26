namespace StrikeKings.Core
{
    public enum NowOrNeverExecutionState
    {
        None = 0,
        Committed,
        PreparingExecution,
        Executing,
        AwaitingFinalization,
        Failed,
        Finalizing,
        AwaitingResolutionRelease,
        Finalized
    }
}