namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private PlayerState pendingResourceVictoryPlayer;

        private ResourceTransactionResult?
            pendingResourceVictoryTransaction;

        private int pendingResourceVictoryTurnNumber;

        private MatchPhase pendingResourceVictoryPhase;

        public bool HasPendingResourceVictory =>
            !IsDisposed &&
            Match.IsActive &&
            pendingResourceVictoryPlayer != null &&
            pendingResourceVictoryTransaction.HasValue;

        internal ResourceVictoryCommandResult ResolveResourceVictory(
            PlayerState affectedPlayer,
            ResourceTransactionResult transactionResult)
        {
            MatchCommandOutcome? blockReason =
                GetPhaseCommandBlockReason();

            if (blockReason.HasValue)
            {
                return new ResourceVictoryCommandResult(
                    affectedPlayer?.PlayerId,
                    blockReason.Value);
            }

            isExecutingCommand = true;

            try
            {
                return DispatchResourceVictory(
                    affectedPlayer,
                    transactionResult);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        internal ResourceVictoryCommandResult
            RetryPendingResourceVictory(int affectedPlayerId)
        {
            MatchCommandOutcome? blockReason =
                GetCommandBlockReason();

            if (blockReason.HasValue)
            {
                return new ResourceVictoryCommandResult(
                    affectedPlayerId,
                    blockReason.Value);
            }

            if (!HasPendingResourceVictory ||
                pendingResourceVictoryPlayer.PlayerId !=
                    affectedPlayerId ||
                pendingResourceVictoryTurnNumber !=
                    Match.TurnNumber ||
                pendingResourceVictoryPhase !=
                    Match.CurrentPhase)
            {
                return new ResourceVictoryCommandResult(
                    affectedPlayerId,
                    MatchCommandOutcome.InvalidContext);
            }

            isExecutingCommand = true;

            try
            {
                return DispatchResourceVictory(
                    pendingResourceVictoryPlayer,
                    pendingResourceVictoryTransaction.Value);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        private ResourceVictoryCommandResult DispatchResourceVictory(
            PlayerState affectedPlayer,
            ResourceTransactionResult transactionResult)
        {
            VictoryResolutionResult victoryResult =
                VictoryResolver.ResolveResourceVictory(
                    affectedPlayer,
                    transactionResult);

            if (victoryResult.Success)
            {
                ClearPendingResourceVictory();

                return new ResourceVictoryCommandResult(
                    affectedPlayer?.PlayerId,
                    MatchCommandOutcome.MatchCompleted,
                    transactionResult,
                    victoryResult);
            }

            if (victoryResult.Outcome ==
                VictoryResolutionOutcome.NoVictory)
            {
                return new ResourceVictoryCommandResult(
                    affectedPlayer?.PlayerId,
                    MatchCommandOutcome.Completed,
                    transactionResult,
                    victoryResult);
            }

            if (victoryResult.Outcome ==
                    VictoryResolutionOutcome.ResolutionCleanupRequired ||
                victoryResult.Outcome ==
                    VictoryResolutionOutcome.StateRejected)
            {
                pendingResourceVictoryPlayer =
                    affectedPlayer;

                pendingResourceVictoryTransaction =
                    transactionResult;

                pendingResourceVictoryTurnNumber =
                    Match.TurnNumber;

                pendingResourceVictoryPhase =
                    Match.CurrentPhase;
            }

            return new ResourceVictoryCommandResult(
                affectedPlayer?.PlayerId,
                MatchCommandOutcome.VictoryResolutionRejected,
                transactionResult,
                victoryResult);
        }

        private void ClearPendingResourceVictory()
        {
            pendingResourceVictoryPlayer = null;
            pendingResourceVictoryTransaction = null;
            pendingResourceVictoryTurnNumber = 0;
            pendingResourceVictoryPhase = MatchPhase.None;
        }
    }
}