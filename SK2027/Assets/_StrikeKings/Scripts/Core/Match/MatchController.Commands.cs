namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private bool isExecutingCommand;

        public bool IsExecutingCommand =>
            isExecutingCommand || GameplayObserverMutationGuard.IsActive;

        private MatchCommandOutcome? GetCommandBlockReason()
        {
            if (IsDisposed ||
                IsInitializingMatch ||
                !Match.IsActive)
            {
                return MatchCommandOutcome.InvalidContext;
            }

            if (IsExecutingCommand)
            {
                return MatchCommandOutcome.CommandInProgress;
            }

            if (Match.IsResolving)
            {
                return MatchCommandOutcome.ResolutionInProgress;
            }

            return null;
        }
    }
}
