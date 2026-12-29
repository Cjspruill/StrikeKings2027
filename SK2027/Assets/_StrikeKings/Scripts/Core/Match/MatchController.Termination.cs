namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        public bool CanAbortMatch()
        {
            return !GetAbortBlockReason().HasValue;
        }

        public MatchAbortCommandResult AbortMatch()
        {
            MatchStatus statusBefore =
                Match.Status;

            MatchPhase phaseBefore =
                Match.CurrentPhase;

            MatchAbortCommandResult Finish(
                MatchCommandOutcome outcome)
            {
                return new MatchAbortCommandResult(
                    outcome,
                    statusBefore,
                    Match.Status,
                    phaseBefore,
                    Match.CurrentPhase,
                    Match.TurnNumber,
                    Match.RoundNumber);
            }

            MatchCommandOutcome? blockReason =
                GetAbortBlockReason();

            if (blockReason.HasValue)
            {
                return Finish(blockReason.Value);
            }

            isExecutingCommand = true;

            try
            {
                if (!Match.TryAbortMatch())
                {
                    return Finish(
                        MatchCommandOutcome.InvalidContext);
                }

                ClearPendingOutcomeEvidence();

                return Finish(
                    MatchCommandOutcome.Completed);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        private MatchCommandOutcome? GetAbortBlockReason()
        {
            if (IsDisposed ||
                (Match.Status != MatchStatus.Active &&
                 Match.Status != MatchStatus.Initializing))
            {
                return MatchCommandOutcome.InvalidContext;
            }

            if (IsInitializingMatch || IsExecutingCommand)
            {
                return MatchCommandOutcome.CommandInProgress;
            }

            if (Match.IsResolving || HasInFlightReactionSelection)
            {
                return MatchCommandOutcome.ResolutionInProgress;
            }

            return null;
        }

        private void ClearPendingOutcomeEvidence()
        {
            pendingBeginDrawVictory = null;

            pendingCleanupExchangeVictory = null;

            ClearPendingResourceVictory();

            pendingNowOrNeverEvidence = null;

            pendingAbortedNowOrNeverFinalization = null;
        }
    }
}