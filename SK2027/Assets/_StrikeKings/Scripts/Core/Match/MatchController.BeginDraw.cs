namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private BeginDrawPhaseResult pendingBeginDrawVictory;

        public bool HasPendingBeginDrawVictory =>
            !IsDisposed &&
            Match.IsActive &&
            pendingBeginDrawVictory != null;

        public bool CanResolveBeginDraw(int playerId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
            {
                return false;
            }

            if (!PhaseManager.CanProcessOwnTurnPhase(
                playerId,
                MatchPhase.BeginDraw))
            {
                return false;
            }

            return Match.ActivePlayer != null &&
                Match.ActivePlayer.CardOperations
                    .LastResolvedTurnNumber < Match.TurnNumber;
        }

        public BeginDrawCommandResult ResolveBeginDraw(
            int playerId)
        {
            MatchCommandOutcome? blockReason =
                GetAuthorizedGameplayCommandBlockReason(
                    ReactionDispatchAction.BeginDraw);

            if (blockReason.HasValue)
            {
                return new BeginDrawCommandResult(
                    playerId,
                    blockReason.Value);
            }

            if (HasPendingVictory)
            {
                return new BeginDrawCommandResult(
                    playerId,
                    MatchCommandOutcome.PendingVictory);
            }

            isExecutingCommand = true;

            try
            {
                BeginDrawPhaseResult phaseResult =
                    PhaseManager.ResolveBeginDraw(playerId);

                if (!phaseResult.Success &&
                    !(phaseResult.IsDefeated &&
                      phaseResult.DrawRecorded))
                {
                    return new BeginDrawCommandResult(
                        playerId,
                        MatchCommandOutcome.PhaseRejected,
                        phaseResult);
                }

                if (phaseResult.IsDefeated)
                {
                    pendingBeginDrawVictory = phaseResult;
                }

                return DispatchBeginDrawVictory(phaseResult);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        public BeginDrawCommandResult RetryPendingBeginDrawVictory(
            int playerId)
        {
            MatchCommandOutcome? blockReason =
                GetCommandBlockReason();

            if (blockReason.HasValue)
            {
                return new BeginDrawCommandResult(
                    playerId,
                    blockReason.Value);
            }

            if (!HasPendingBeginDrawVictory ||
                pendingBeginDrawVictory.PlayerId != playerId ||
                pendingBeginDrawVictory.TurnNumber !=
                    Match.TurnNumber ||
                Match.CurrentPhase != MatchPhase.BeginDraw)
            {
                return new BeginDrawCommandResult(
                    playerId,
                    MatchCommandOutcome.InvalidContext);
            }

            isExecutingCommand = true;

            try
            {
                return DispatchBeginDrawVictory(
                    pendingBeginDrawVictory);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        private BeginDrawCommandResult DispatchBeginDrawVictory(
            BeginDrawPhaseResult phaseResult)
        {
            VictoryResolutionResult victoryResult =
                VictoryResolver.ResolveBeginDrawVictory(
                    phaseResult);

            if (phaseResult.IsDefeated &&
                victoryResult.Success)
            {
                pendingBeginDrawVictory = null;

                return new BeginDrawCommandResult(
                    phaseResult.PlayerId,
                    MatchCommandOutcome.MatchCompleted,
                    phaseResult,
                    victoryResult);
            }

            if (!phaseResult.IsDefeated &&
                victoryResult.Outcome ==
                    VictoryResolutionOutcome.NoVictory)
            {
                return new BeginDrawCommandResult(
                    phaseResult.PlayerId,
                    MatchCommandOutcome.Completed,
                    phaseResult,
                    victoryResult);
            }

            return new BeginDrawCommandResult(
                phaseResult.PlayerId,
                MatchCommandOutcome.VictoryResolutionRejected,
                phaseResult,
                victoryResult);
        }
    }
}
