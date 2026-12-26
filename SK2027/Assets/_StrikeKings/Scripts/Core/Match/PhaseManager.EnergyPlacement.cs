using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class PhaseManager
    {
        public IReadOnlyList<CardInstance>
            GetEligibleEnergyCards(int playerId)
        {
            if (!CanProcessEnergyPlacementPhase(
                playerId))
            {
                return Array.Empty<CardInstance>();
            }

            PlayerState player = Match.ActivePlayer;

            var eligibleCards =
                new List<CardInstance>();

            var handCards =
                player.GetCardsInZone(
                    CardZone.Hand);

            foreach (CardInstance card in handCards)
            {
                if (player.Energy.CanPlaceEnergy(
                    card.InstanceId))
                {
                    eligibleCards.Add(card);
                }
            }

            return eligibleCards.AsReadOnly();
        }

        public bool CanPlaceEnergy(
            int playerId,
            int instanceId)
        {
            if (!CanProcessEnergyPlacementPhase(
                playerId))
            {
                return false;
            }

            return Match.ActivePlayer.Energy
                .CanPlaceEnergy(instanceId);
        }

        internal EnergyPlacementPhaseResult
            ResolveEnergyPlacement(
                int playerId,
                int instanceId)
        {
            int turnNumber = Match.TurnNumber;

            EnergyPlacementPhaseResult Finish(
                EnergyPlacementPhaseOutcome outcome,
                ResourceTransactionResult?
                    transactionResult = null)
            {
                return new EnergyPlacementPhaseResult(
                    playerId,
                    turnNumber,
                    instanceId,
                    outcome,
                    transactionResult);
            }

            if (!CanProcessEnergyPlacementPhase(
                playerId))
            {
                return Finish(
                    EnergyPlacementPhaseOutcome
                        .InvalidContext);
            }

            PlayerState player = Match.ActivePlayer;

            if (!player.Energy.CanPlaceEnergy(
                instanceId))
            {
                return Finish(
                    EnergyPlacementPhaseOutcome
                        .CardNotEligible);
            }

            if (!Match.TryBeginResolution())
            {
                return Finish(
                    EnergyPlacementPhaseOutcome
                        .ResolutionRejected);
            }

            ResourceTransactionResult transactionResult;

            bool resolutionEnded = false;

            try
            {
                transactionResult =
                    player.ResourceResolver
                        .TryPlaceEnergy(instanceId);
            }
            finally
            {
                resolutionEnded =
                    Match.TryEndResolution();
            }

            if (!resolutionEnded)
            {
                return Finish(
                    EnergyPlacementPhaseOutcome
                        .ResolutionRejected,

                    transactionResult);
            }

            if (!transactionResult.Success)
            {
                return Finish(
                    EnergyPlacementPhaseOutcome
                        .TransactionRejected,

                    transactionResult);
            }

            return Finish(
                EnergyPlacementPhaseOutcome.Completed,
                transactionResult);
        }

        internal bool TryCompleteEnergyPhase(
            int playerId)
        {
            if (!CanProcessEnergyPlacementPhase(
                playerId))
            {
                return false;
            }

            return Match.TryAdvancePhase(
                MatchPhase.Attack);
        }

        private bool CanProcessEnergyPlacementPhase(
            int playerId)
        {
            if (!CanProcessOwnTurnPhase(
                playerId,
                MatchPhase.EnergyPlacement))
            {
                return false;
            }

            return Match.ActivePlayer.CardOperations
                .LastResolvedTurnNumber ==
                    Match.TurnNumber;
        }
    }
}