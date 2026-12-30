namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        internal NowOrNeverCommandResult PlayNowOrNever(
            int playerId,
            int cardInstanceId)
        {
            MatchPhase phaseBefore =
                Match.CurrentPhase;

            MatchCommandOutcome? blockReason =
                GetAuthorizedGameplayCommandBlockReason(
                    ReactionDispatchAction.PlayNowOrNever);

            if (blockReason.HasValue)
            {
                return new NowOrNeverCommandResult(
                    playerId,
                    blockReason.Value,
                    phaseBefore,
                    Match.CurrentPhase);
            }

            isExecutingCommand = true;

            try
            {
                NowOrNeverCommitmentResult commitment =
                    NowOrNeverCommitments.TryCommit(
                        playerId,
                        cardInstanceId);

                if (!commitment.Success)
                {
                    return new NowOrNeverCommandResult(
                        playerId,
                        MatchCommandOutcome.PhaseRejected,
                        phaseBefore,
                        Match.CurrentPhase,
                        commitmentResult: commitment);
                }

                return ExecuteCommittedNowOrNever(
                    commitment.Commitment,
                    commitment);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        internal NowOrNeverCommandResult
            RetryCommittedNowOrNeverResolution(
                int playerId,
                NowOrNeverCommitment expectedCommitment)
        {
            MatchPhase phaseBefore =
                Match.CurrentPhase;

            NowOrNeverCommandResult Reject(
                MatchCommandOutcome outcome)
            {
                return new NowOrNeverCommandResult(
                    playerId,
                    outcome,
                    phaseBefore,
                    Match.CurrentPhase);
            }

            if (IsDisposed ||
                IsInitializingMatch ||
                !Match.IsActive)
            {
                return Reject(
                    MatchCommandOutcome.InvalidContext);
            }

            if (IsExecutingCommand)
            {
                return Reject(
                    MatchCommandOutcome.CommandInProgress);
            }

            if (HasPendingVictory)
            {
                return Reject(
                    MatchCommandOutcome.PendingVictory);
            }

            if (!NowOrNeverCommitments
                    .OwnsCurrentCommitment(
                        expectedCommitment) ||
                expectedCommitment.PlayerId != playerId)
            {
                return Reject(
                    MatchCommandOutcome.InvalidContext);
            }

            switch (expectedCommitment.State)
            {
                case NowOrNeverExecutionState.Committed:

                case NowOrNeverExecutionState.Failed:

                case NowOrNeverExecutionState
                    .AwaitingFinalization:

                case NowOrNeverExecutionState
                    .AwaitingResolutionRelease:

                    break;

                default:
                    return Reject(
                        MatchCommandOutcome.PhaseRejected);
            }

            isExecutingCommand = true;

            try
            {
                return ExecuteCommittedNowOrNever(
                    expectedCommitment);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        private NowOrNeverCommandResult
            ExecuteCommittedNowOrNever(
                NowOrNeverCommitment commitment,
                NowOrNeverCommitmentResult?
                    commitmentResult = null)
        {
            MatchPhase phaseBefore =
                Match.CurrentPhase;

            NowOrNeverExecutionResult?
                executionResult = null;

            NowOrNeverFinalizationResult?
                finalizationResult = null;

            NowOrNeverCommandResult Finish(
                MatchCommandOutcome outcome,
                NowOrNeverCommandResult progression = null)
            {
                return new NowOrNeverCommandResult(
                    commitment.PlayerId,
                    outcome,
                    phaseBefore,
                    Match.CurrentPhase,
                    progression?.Evidence,
                    progression?.VictoryResult,
                    commitment,
                    commitmentResult,
                    executionResult,
                    finalizationResult,
                    progression?.Finalization);
            }

            // Only an unexecuted commitment may consume
            // Energy and roll dice.

            if (commitment.State ==
                NowOrNeverExecutionState.Committed)
            {
                executionResult =
                    NowOrNeverExecutions.TryExecute(
                        commitment);
            }

            // Finalization may also clean up an aborted
            // execution, without generating victory evidence.

            finalizationResult =
                NowOrNeverFinalizations.TryFinalize(
                    commitment);

            if (!finalizationResult.Value.Success)
            {
                return Finish(
                    MatchCommandOutcome.PhaseRejected);
            }

            NowOrNeverFinalization finalization =
                finalizationResult.Value.Finalization;

            NowOrNeverCommandResult progression;

            if (finalization.HasVictoryEvidence)
            {
                progression =
                    DispatchNowOrNeverOutcome(
                        finalization.VictoryEvidence);
            }
            else
            {
                progression =
                    DispatchAbortedNowOrNeverOutcome(
                        finalization);
            }

            return Finish(
                progression.Outcome,
                progression);
        }
    }
}

