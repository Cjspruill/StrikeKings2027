namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private NowOrNeverVictoryEvidence
            pendingNowOrNeverEvidence;

        private NowOrNeverFinalization
            pendingAbortedNowOrNeverFinalization;

        public bool HasPendingNowOrNeverResolution =>
            !IsDisposed &&
            Match.IsActive &&
            (pendingNowOrNeverEvidence != null ||
             pendingAbortedNowOrNeverFinalization != null);

        internal NowOrNeverCommandResult
            ResolveNowOrNeverOutcome(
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
                return DispatchNowOrNeverOutcome(
                    evidence);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        internal NowOrNeverCommandResult
            RetryPendingNowOrNeverResolution(
                int playerId)
        {
            MatchCommandOutcome? blockReason =
                GetCommandBlockReason();

            NowOrNeverCommandResult Reject(
                MatchCommandOutcome outcome)
            {
                return new NowOrNeverCommandResult(
                    playerId,
                    outcome,
                    Match.CurrentPhase,
                    Match.CurrentPhase);
            }

            if (blockReason.HasValue)
            {
                return Reject(blockReason.Value);
            }

            if (!HasPendingNowOrNeverResolution ||
                Match.CurrentPhase != MatchPhase.Attack ||
                Match.ActivePlayerId != playerId)
            {
                return Reject(
                    MatchCommandOutcome.InvalidContext);
            }

            if (pendingNowOrNeverEvidence != null)
            {
                if (pendingNowOrNeverEvidence.PlayerId !=
                        playerId ||
                    pendingNowOrNeverEvidence.TurnNumber !=
                        Match.TurnNumber)
                {
                    return Reject(
                        MatchCommandOutcome.InvalidContext);
                }
            }
            else if (
                pendingAbortedNowOrNeverFinalization
                    .PlayerId != playerId ||
                pendingAbortedNowOrNeverFinalization
                    .TurnNumber != Match.TurnNumber)
            {
                return Reject(
                    MatchCommandOutcome.InvalidContext);
            }

            isExecutingCommand = true;

            try
            {
                if (pendingNowOrNeverEvidence != null)
                {
                    return DispatchNowOrNeverOutcome(
                        pendingNowOrNeverEvidence);
                }

                return DispatchAbortedNowOrNeverOutcome(
                    pendingAbortedNowOrNeverFinalization);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        private NowOrNeverCommandResult
            DispatchNowOrNeverOutcome(
                NowOrNeverVictoryEvidence evidence)
        {
            MatchPhase phaseBefore =
                Match.CurrentPhase;

            NowOrNeverFinalization finalization =
                Match.CurrentNowOrNeverFinalization;

            bool authoritative =
                finalization != null &&
                evidence != null &&
                ReferenceEquals(
                    finalization.VictoryEvidence,
                    evidence);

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
                    victoryResult,
                    finalization: authoritative
                        ? finalization
                        : null);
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

                pendingNowOrNeverEvidence = evidence;

                return Finish(
                    MatchCommandOutcome.PhaseRejected);
            }

            if (authoritative ||
                victoryResult.Outcome ==
                    VictoryResolutionOutcome
                        .ResolutionCleanupRequired)
            {
                pendingNowOrNeverEvidence = evidence;
            }

            return Finish(
                MatchCommandOutcome
                    .VictoryResolutionRejected);
        }

        private NowOrNeverCommandResult
            DispatchAbortedNowOrNeverOutcome(
                NowOrNeverFinalization finalization)
        {
            MatchPhase phaseBefore =
                Match.CurrentPhase;

            NowOrNeverCommandResult Finish(
                MatchCommandOutcome outcome)
            {
                return new NowOrNeverCommandResult(
                    finalization?.PlayerId,
                    outcome,
                    phaseBefore,
                    Match.CurrentPhase,
                    finalization: finalization);
            }

            if (finalization == null ||
                !finalization.WasAborted ||
                finalization.HasVictoryEvidence ||
                !ReferenceEquals(
                    Match.CurrentNowOrNeverFinalization,
                    finalization) ||
                Match.IsResolving ||
                Match.CurrentPhase != MatchPhase.Attack)
            {
                return Finish(
                    MatchCommandOutcome.InvalidContext);
            }

            bool completed =
                PhaseManager
                    .TryCompleteAttackPhaseAfterFailedNowOrNever(
                        finalization.PlayerId);

            if (!completed)
            {
                pendingAbortedNowOrNeverFinalization =
                    finalization;

                return Finish(
                    MatchCommandOutcome.PhaseRejected);
            }

            pendingAbortedNowOrNeverFinalization = null;

            return Finish(
                MatchCommandOutcome.Completed);
        }
    }
}