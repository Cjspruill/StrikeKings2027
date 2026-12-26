namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private NowOrNeverVictoryEvidence
            pendingNowOrNeverEvidence;

        public bool HasPendingNowOrNeverResolution =>
            !IsDisposed &&
            Match.IsActive &&
            pendingNowOrNeverEvidence != null;

        internal NowOrNeverCommandResult ResolveNowOrNeverOutcome(
            NowOrNeverVictoryEvidence evidence)
        {
            MatchCommandOutcome? blockReason =
                GetPhaseCommandBlockReason();

            if (blockReason.HasValue)
            {
                return new NowOrNeverCommandResult(
                    evidence?.PlayerId,
                    blockReason.Value,
                    Match.CurrentPhase,
                    Match.CurrentPhase);
            }

            isExecutingCommand = true;

            try
            {
                return DispatchNowOrNeverOutcome(evidence);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        internal NowOrNeverCommandResult
            RetryPendingNowOrNeverResolution(int playerId)
        {
            MatchCommandOutcome? blockReason =
                GetCommandBlockReason();

            if (blockReason.HasValue)
            {
                return new NowOrNeverCommandResult(
                    playerId,
                    blockReason.Value,
                    Match.CurrentPhase,
                    Match.CurrentPhase);
            }

            if (!HasPendingNowOrNeverResolution ||
                pendingNowOrNeverEvidence.PlayerId != playerId ||
                pendingNowOrNeverEvidence.TurnNumber !=
                    Match.TurnNumber ||
                Match.CurrentPhase != MatchPhase.Attack)
            {
                return new NowOrNeverCommandResult(
                    playerId,
                    MatchCommandOutcome.InvalidContext,
                    Match.CurrentPhase,
                    Match.CurrentPhase);
            }

            isExecutingCommand = true;

            try
            {
                return DispatchNowOrNeverOutcome(
                    pendingNowOrNeverEvidence);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        private NowOrNeverCommandResult DispatchNowOrNeverOutcome(
            NowOrNeverVictoryEvidence evidence)
        {
            MatchPhase phaseBefore =
                Match.CurrentPhase;

            VictoryResolutionResult victoryResult =
                VictoryResolver.ResolveNowOrNeverVictory(
                    evidence);

            NowOrNeverCommandResult Finish(
                MatchCommandOutcome outcome)
            {
                return new NowOrNeverCommandResult(
                    evidence?.PlayerId,
                    outcome,
                    phaseBefore,
                    Match.CurrentPhase,
                    evidence,
                    victoryResult);
            }

            if (victoryResult.Success)
            {
                pendingNowOrNeverEvidence = null;

                return Finish(
                    MatchCommandOutcome.MatchCompleted);
            }

            if (victoryResult.Outcome ==
                VictoryResolutionOutcome.NoVictory)
            {
                bool completed =
                    PhaseManager
                        .TryCompleteAttackPhaseAfterFailedNowOrNever(
                            evidence.PlayerId);

                if (completed)
                {
                    pendingNowOrNeverEvidence = null;

                    return Finish(
                        MatchCommandOutcome.Completed);
                }

                // The attempt is committed, but the phase
                // transition could not be finalized.
                pendingNowOrNeverEvidence = evidence;

                return Finish(
                    MatchCommandOutcome.PhaseRejected);
            }

            if (victoryResult.Outcome ==
                VictoryResolutionOutcome.ResolutionCleanupRequired)
            {
                pendingNowOrNeverEvidence = evidence;
            }

            return Finish(
                MatchCommandOutcome.VictoryResolutionRejected);
        }
    }
}