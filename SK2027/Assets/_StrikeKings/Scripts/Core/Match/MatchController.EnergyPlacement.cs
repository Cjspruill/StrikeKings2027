using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        public IReadOnlyList<CardInstance> GetEligibleEnergyCards(
            int playerId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
            {
                return Array.Empty<CardInstance>();
            }

            return PhaseManager.GetEligibleEnergyCards(
                playerId);
        }

        public bool CanPlaceEnergy(
            int playerId,
            int instanceId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
                return false;

            return PhaseManager.CanPlaceEnergy(
                playerId,
                instanceId);
        }

        public bool CanCompleteEnergyPhase(int playerId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
                return false;

            if (!PhaseManager.CanProcessOwnTurnPhase(
                playerId,
                MatchPhase.EnergyPlacement))
            {
                return false;
            }

            return Match.ActivePlayer != null &&
                Match.ActivePlayer.CardOperations
                    .LastResolvedTurnNumber ==
                        Match.TurnNumber;
        }

        public EnergyPlacementCommandResult ResolveEnergyPlacement(
            int playerId,
            int instanceId)
        {
            MatchCommandOutcome? blockReason =
                GetAuthorizedGameplayCommandBlockReason(
                    ReactionDispatchAction.PlaceEnergy);

            if (blockReason.HasValue)
            {
                return new EnergyPlacementCommandResult(
                    playerId,
                    instanceId,
                    blockReason.Value);
            }

            isExecutingCommand = true;

            try
            {
                EnergyPlacementPhaseResult phaseResult =
                    PhaseManager.ResolveEnergyPlacement(
                        playerId,
                        instanceId);

                MatchCommandOutcome outcome =
                    phaseResult.Success
                        ? MatchCommandOutcome.Completed
                        : MatchCommandOutcome.PhaseRejected;

                return new EnergyPlacementCommandResult(
                    playerId,
                    instanceId,
                    outcome,
                    phaseResult);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        public PhaseCompletionCommandResult CompleteEnergyPhase(
            int playerId)
        {
            return ExecutePhaseCompletion(
                playerId,
                PhaseManager.TryCompleteEnergyPhase,
                ReactionDispatchAction.CompleteEnergy);
        }
    }
}
