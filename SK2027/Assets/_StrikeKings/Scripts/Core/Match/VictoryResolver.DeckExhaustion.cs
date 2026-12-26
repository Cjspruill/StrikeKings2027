namespace StrikeKings.Core
{
    public sealed partial class VictoryResolver
    {
        internal VictoryResolutionResult ResolveBeginDrawVictory(
            BeginDrawPhaseResult result)
        {
            if (!Match.IsActive)
                return Reject(VictoryResolutionOutcome.InvalidContext);

            if (Match.IsResolving)
                return Reject(VictoryResolutionOutcome.ResolutionInProgress);

            if (result == null)
                return Reject(VictoryResolutionOutcome.InvalidEvidence);

            PlayerState player = Match.ActivePlayer;

            if (player == null ||
                result.PlayerId != player.PlayerId ||
                result.TurnNumber != Match.TurnNumber)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            if (!result.IsDefeated)
            {
                if (Match.CurrentPhase != MatchPhase.EnergyPlacement)
                {
                    return Reject(
                        VictoryResolutionOutcome.InvalidContext);
                }

                if (result.Success &&
                    result.DrawRecorded &&
                    result.DrawResult != null &&
                    result.DrawResult.OwnerId == player.PlayerId &&
                    !result.DrawResult.IsDefeated &&
                    player.CardOperations.LastResolvedTurnNumber ==
                        Match.TurnNumber &&
                    player.IsActive)
                {
                    return Reject(
                        VictoryResolutionOutcome.NoVictory);
                }

                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            if (Match.CurrentPhase != MatchPhase.BeginDraw)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidContext);
            }

            if (!result.DrawRecorded ||
                result.DrawResult == null ||
                result.DrawResult.OwnerId != player.PlayerId ||
                !result.DrawResult.IsDefeated ||
                player.CardOperations.LastResolvedTurnNumber !=
                    Match.TurnNumber)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            return ResolveDeckExhaustionVictory(
                player,
                result.DrawResult.DrawResult);
        }

        internal VictoryResolutionResult ResolveCleanupExchangeVictory(
            CleanupExchangePhaseResult result)
        {
            if (!Match.IsActive)
                return Reject(VictoryResolutionOutcome.InvalidContext);

            if (Match.IsResolving)
                return Reject(VictoryResolutionOutcome.ResolutionInProgress);

            if (result == null)
                return Reject(VictoryResolutionOutcome.InvalidEvidence);

            if (Match.CurrentPhase != MatchPhase.Cleanup)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidContext);
            }

            PlayerState player = Match.ActivePlayer;

            if (player == null ||
                result.PlayerId != player.PlayerId ||
                result.TurnNumber != Match.TurnNumber)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            CleanupExchangeResult exchangeResult =
                result.ExchangeResult;

            if (!result.ExchangeRecorded ||
                exchangeResult == null ||
                exchangeResult.OwnerId != player.PlayerId ||
                exchangeResult.TurnNumber != Match.TurnNumber ||
                !player.CardOperations.IsCleanupExchangeResolved(
                    Match.TurnNumber))
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            if (!result.IsDefeated)
            {
                if (result.Success &&
                    !exchangeResult.IsDefeated &&
                    player.IsActive)
                {
                    return Reject(
                        VictoryResolutionOutcome.NoVictory);
                }

                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            if (!exchangeResult.IsDefeated ||
                !exchangeResult.WasDiscarded ||
                exchangeResult.DiscardedCard.InstanceId !=
                    result.SelectedInstanceId)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            return ResolveDeckExhaustionVictory(
                player,
                exchangeResult.DrawResult);
        }

        private VictoryResolutionResult ResolveDeckExhaustionVictory(
            PlayerState player,
            DrawSequenceResult sequence)
        {
            if (sequence == null || !sequence.IsDefeated)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            ResourceTransactionResult? lethalTransaction = null;

            foreach (DeckRefreshResult refresh in sequence.RefreshResults)
            {
                if (refresh == null)
                {
                    return Reject(
                        VictoryResolutionOutcome.InvalidEvidence);
                }

                if (!refresh.IsDefeated)
                    continue;

                if (lethalTransaction.HasValue ||
                    !refresh.ResourceResult.HasValue)
                {
                    return Reject(
                        VictoryResolutionOutcome.InvalidEvidence);
                }

                ResourceTransactionResult transaction =
                    refresh.ResourceResult.Value;

                if (!transaction.Success ||
                    !transaction.IsDefeated ||
                    transaction.DefeatPrevented ||
                    transaction.OwnerId != player.PlayerId ||
                    transaction.Type !=
                        ResourceTransactionType.DeckExhaustion)
                {
                    return Reject(
                        VictoryResolutionOutcome.InvalidEvidence);
                }

                lethalTransaction = transaction;
            }

            if (!lethalTransaction.HasValue)
            {
                return Reject(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            return ResolveResourceVictory(
                player,
                lethalTransaction.Value);
        }

        private static VictoryResolutionResult Reject(
            VictoryResolutionOutcome outcome)
        {
            return new VictoryResolutionResult(outcome);
        }
    }
}