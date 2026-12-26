namespace StrikeKings.Core
{
    public sealed partial class VictoryResolver
    {
        internal VictoryResolutionResult ResolveNowOrNeverVictory(
            NowOrNeverVictoryEvidence evidence)
        {
            VictoryResolutionOutcome? rejection =
                GetNowOrNeverRejection(
                    Match,
                    evidence);

            if (rejection.HasValue)
            {
                return Reject(rejection.Value);
            }

            if (!evidence.HasMatchingDice)
            {
                return Reject(
                    VictoryResolutionOutcome.NoVictory);
            }

            PlayerState player =
                Match.ActivePlayer;

            PlayerState opponent =
                Match.GetOpponent(player.PlayerId);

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

        internal static bool CanResolveFailedNowOrNever(
            MatchState match,
            NowOrNeverVictoryEvidence evidence)
        {
            return evidence != null &&
                evidence.HasValidDice &&
                !evidence.HasMatchingDice &&
                !GetNowOrNeverRejection(
                    match,
                    evidence).HasValue;
        }

        private static VictoryResolutionOutcome?
            GetNowOrNeverRejection(
                MatchState match,
                NowOrNeverVictoryEvidence evidence)
        {
            if (match == null || !match.IsActive)
            {
                return VictoryResolutionOutcome
                    .InvalidContext;
            }

            if (match.IsResolving)
            {
                return VictoryResolutionOutcome
                    .ResolutionInProgress;
            }

            if (match.CurrentPhase != MatchPhase.Attack ||
                match.HasCommittedOrdinaryAttackThisTurn)
            {
                return VictoryResolutionOutcome
                    .InvalidContext;
            }

            if (evidence == null ||
                !ReferenceEquals(evidence.Match, match) ||
                evidence.TurnNumber != match.TurnNumber ||
                !evidence.HasValidDice)
            {
                return VictoryResolutionOutcome
                    .InvalidEvidence;
            }

            if (!match.HasCommittedNowOrNeverThisTurn ||
                !ReferenceEquals(
                    match.CurrentNowOrNeverFinalization
                        ?.VictoryEvidence,
                    evidence))
            {
                return VictoryResolutionOutcome
                    .InvalidEvidence;
            }

            PlayerState player = match.ActivePlayer;

            if (player == null ||
                player.PlayerId != evidence.PlayerId)
            {
                return VictoryResolutionOutcome
                    .InvalidEvidence;
            }

            PlayerState opponent =
                match.GetOpponent(player.PlayerId);

            if (player.IsDisposed ||
                opponent.IsDisposed ||
                !player.IsActive ||
                !opponent.IsActive)
            {
                return VictoryResolutionOutcome
                    .StateRejected;
            }

            if (player.CardOperations
                    .LastResolvedTurnNumber !=
                match.TurnNumber)
            {
                return VictoryResolutionOutcome
                    .InvalidContext;
            }

            if (!IsValidNowOrNeverCard(
                match,
                player,
                evidence.Card))
            {
                return VictoryResolutionOutcome
                    .InvalidEvidence;
            }

            if (!IsValidNowOrNeverCost(
                player,
                evidence.CostResult))
            {
                return VictoryResolutionOutcome
                    .InvalidEvidence;
            }

            if (HasUnresolvedCards(match.PlayerOne) ||
                HasUnresolvedCards(match.PlayerTwo))
            {
                return VictoryResolutionOutcome
                    .ResolutionCleanupRequired;
            }

            return null;
        }

        internal static bool IsValidNowOrNeverCard(
            MatchState match,
            PlayerState player,
            CardInstance card)
        {
            if (match == null ||
                player == null ||
                card == null ||
                card.OwnerId != player.PlayerId ||
                card.CardType != CardType.NowOrNever)
            {
                return false;
            }

            if (!match.ZoneManager.IsRegistered(
                card.InstanceId))
            {
                return false;
            }

            if (!ReferenceEquals(
                match.ZoneManager.GetCard(card.InstanceId),
                card))
            {
                return false;
            }

            return match.ZoneManager.GetZone(
                card.InstanceId) == CardZone.DiscardPile;
        }

        private static bool IsValidNowOrNeverCost(
            PlayerState player,
            ResourceTransactionResult cost)
        {
            if (!cost.Success ||
                cost.Type !=
                    ResourceTransactionType.NowOrNeverCost ||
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
                cost.DurabilityBefore !=
                    cost.DurabilityAfter ||
                cost.DurabilityAfter !=
                    player.Durability.CurrentDurability)
            {
                return false;
            }

            return true;
        }
    }
}