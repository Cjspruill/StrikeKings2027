namespace StrikeKings.Core
{
    public sealed partial class VictoryResolver
    {
        internal VictoryResolutionResult ResolveNowOrNeverVictory(
            NowOrNeverVictoryEvidence evidence)
        {
            if (!Match.IsActive)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidContext);
            }

            if (Match.IsResolving)
            {
                return Reject(
                    VictoryResolutionOutcome.ResolutionInProgress);
            }

            if (Match.CurrentPhase != MatchPhase.Attack)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidContext);
            }

            if (evidence == null ||
                !ReferenceEquals(evidence.Match, Match) ||
                evidence.TurnNumber != Match.TurnNumber ||
                !evidence.HasValidDice)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            PlayerState player = Match.ActivePlayer;

            if (player == null ||
                player.PlayerId != evidence.PlayerId)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            PlayerState opponent =
                Match.GetOpponent(player.PlayerId);

            if (player.IsDisposed ||
                opponent.IsDisposed ||
                !player.IsActive ||
                !opponent.IsActive)
            {
                return Reject(
                    VictoryResolutionOutcome.StateRejected);
            }

            if (player.CardOperations.LastResolvedTurnNumber !=
                Match.TurnNumber)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidContext);
            }

            if (!IsValidNowOrNeverCard(player, evidence.Card))
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            if (!IsValidNowOrNeverCost(
                player,
                evidence.CostResult))
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            if (HasUnresolvedCards())
            {
                return Reject(
                    VictoryResolutionOutcome.ResolutionCleanupRequired);
            }

            if (!evidence.HasMatchingDice)
            {
                return Reject(
                    VictoryResolutionOutcome.NoVictory);
            }

            if (!Match.TryCompleteMatch(
                player.PlayerId,
                VictoryReason.NowOrNever))
            {
                return Reject(
                    VictoryResolutionOutcome.StateRejected);
            }

            return new VictoryResolutionResult(
                VictoryResolutionOutcome.Completed,
                player.PlayerId,
                opponent.PlayerId,
                VictoryReason.NowOrNever);
        }

        private bool IsValidNowOrNeverCard(
            PlayerState player,
            CardInstance card)
        {
            if (card == null ||
                card.OwnerId != player.PlayerId ||
                card.CardType != CardType.NowOrNever)
            {
                return false;
            }

            if (!Match.ZoneManager.IsRegistered(card.InstanceId))
                return false;

            if (!ReferenceEquals(
                Match.ZoneManager.GetCard(card.InstanceId),
                card))
            {
                return false;
            }

            return Match.ZoneManager.GetZone(card.InstanceId) ==
                CardZone.DiscardPile;
        }

        private static bool IsValidNowOrNeverCost(
            PlayerState player,
            ResourceTransactionResult cost)
        {
            if (!cost.Success ||
                cost.Type != ResourceTransactionType.NowOrNeverCost ||
                cost.OwnerId != player.PlayerId ||
                cost.IsDefeated ||
                cost.DefeatPrevented)
            {
                return false;
            }

            if (cost.EnergyBefore < 2 ||
                cost.EnergyBefore > EnergySystem.MaxEnergy ||
                cost.EnergyAfter != 0 ||
                cost.EnergySpent != cost.EnergyBefore ||
                player.Energy.AvailableEnergy != 0)
            {
                return false;
            }

            if (cost.DurabilityBefore <= 0 ||
                cost.DurabilityBefore != cost.DurabilityAfter ||
                cost.DurabilityAfter !=
                    player.Durability.CurrentDurability)
            {
                return false;
            }

            return true;
        }
    }
}