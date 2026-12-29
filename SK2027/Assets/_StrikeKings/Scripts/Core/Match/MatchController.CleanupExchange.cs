using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private CleanupExchangePhaseResult
            pendingCleanupExchangeVictory;

        public bool HasPendingCleanupExchangeVictory =>
            !IsDisposed &&
            Match.IsActive &&
            pendingCleanupExchangeVictory != null;

        public IReadOnlyList<CardInstance>
            GetEligibleCleanupExchangeCards(int playerId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
            {
                return Array.Empty<CardInstance>();
            }

            return PhaseManager.GetEligibleCleanupExchangeCards(
                playerId);
        }

        public bool CanOfferCleanupExchange(int playerId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
                return false;

            return PhaseManager.CanOfferCleanupExchange(
                playerId);
        }

        public CleanupExchangeCommandResult ResolveCleanupExchange(
            int playerId,
            int? selectedInstanceId)
        {
            MatchCommandOutcome? blockReason =
                GetAuthorizedGameplayCommandBlockReason(
                    ReactionDispatchAction.CleanupExchange);

            if (blockReason.HasValue)
            {
                return new CleanupExchangeCommandResult(
                    playerId,
                    selectedInstanceId,
                    blockReason.Value);
            }

            isExecutingCommand = true;

            try
            {
                CleanupExchangePhaseResult phaseResult =
                    PhaseManager.ResolveCleanupExchange(
                        playerId,
                        selectedInstanceId);

                if (!phaseResult.Success &&
                    !(phaseResult.IsDefeated &&
                      phaseResult.ExchangeRecorded))
                {
                    return new CleanupExchangeCommandResult(
                        playerId,
                        selectedInstanceId,
                        MatchCommandOutcome.PhaseRejected,
                        phaseResult);
                }

                if (phaseResult.IsDefeated)
                {
                    pendingCleanupExchangeVictory = phaseResult;
                }

                return DispatchCleanupExchangeVictory(
                    phaseResult);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        public CleanupExchangeCommandResult
            RetryPendingCleanupExchangeVictory(int playerId)
        {
            MatchCommandOutcome? blockReason =
                GetCommandBlockReason();

            if (blockReason.HasValue)
            {
                return new CleanupExchangeCommandResult(
                    playerId,
                    null,
                    blockReason.Value);
            }

            if (!HasPendingCleanupExchangeVictory ||
                pendingCleanupExchangeVictory.PlayerId != playerId ||
                pendingCleanupExchangeVictory.TurnNumber !=
                    Match.TurnNumber ||
                Match.CurrentPhase != MatchPhase.Cleanup)
            {
                return new CleanupExchangeCommandResult(
                    playerId,
                    null,
                    MatchCommandOutcome.InvalidContext);
            }

            isExecutingCommand = true;

            try
            {
                return DispatchCleanupExchangeVictory(
                    pendingCleanupExchangeVictory);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        private CleanupExchangeCommandResult
            DispatchCleanupExchangeVictory(
                CleanupExchangePhaseResult phaseResult)
        {
            VictoryResolutionResult victoryResult =
                VictoryResolver.ResolveCleanupExchangeVictory(
                    phaseResult);

            if (phaseResult.IsDefeated &&
                victoryResult.Success)
            {
                pendingCleanupExchangeVictory = null;

                return new CleanupExchangeCommandResult(
                    phaseResult.PlayerId,
                    phaseResult.SelectedInstanceId,
                    MatchCommandOutcome.MatchCompleted,
                    phaseResult,
                    victoryResult);
            }

            if (!phaseResult.IsDefeated &&
                victoryResult.Outcome ==
                    VictoryResolutionOutcome.NoVictory)
            {
                return new CleanupExchangeCommandResult(
                    phaseResult.PlayerId,
                    phaseResult.SelectedInstanceId,
                    MatchCommandOutcome.Completed,
                    phaseResult,
                    victoryResult);
            }

            return new CleanupExchangeCommandResult(
                phaseResult.PlayerId,
                phaseResult.SelectedInstanceId,
                MatchCommandOutcome.VictoryResolutionRejected,
                phaseResult,
                victoryResult);
        }
    }
}
