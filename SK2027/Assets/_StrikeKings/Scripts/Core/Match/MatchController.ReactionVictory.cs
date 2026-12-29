namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private SpecialCardFinalization reactionVictoryPermit;
        private bool isDispatchingReactionVictory;

        internal ResourceVictoryCommandResult ResolveReactionSpecialVictoryFromManager(
            ReactionManager manager,
            SpecialCardFinalization finalization)
        {
            if (!RequiresScheduledReactions)
                return ResolveReactionSpecialVictory(finalization);

            if (!IsAuthorizedReactionManager(manager) ||
                !manager.OwnsPendingVictory(finalization) ||
                IsExecutingCommand || IsInitializingMatch || IsDisposed ||
                !Match.IsActive || isDispatchingReactionVictory)
                return new ResourceVictoryCommandResult(
                    finalization?.PlayerId, MatchCommandOutcome.InvalidContext);

            reactionVictoryPermit = finalization;
            isDispatchingReactionVictory = true;

            try
            {
                return ResolveReactionSpecialVictory(finalization);
            }
            finally
            {
                reactionVictoryPermit = null;
                isDispatchingReactionVictory = false;
            }
        }

        internal ResourceVictoryCommandResult
            ResolveReactionSpecialVictory(
                SpecialCardFinalization finalization)
        {
            int? playerId = finalization?.PlayerId;

            ResourceVictoryCommandResult Reject()
            {
                return new ResourceVictoryCommandResult(
                    playerId,
                    MatchCommandOutcome.InvalidContext);
            }

            if (RequiresScheduledReactions)
            {
                if (!isDispatchingReactionVictory ||
                    reactionVictoryPermit == null ||
                    !ReferenceEquals(reactionVictoryPermit, finalization))
                    return Reject();

                // Consume before validating evidence or executing.
                reactionVictoryPermit = null;
            }

            if (finalization == null ||
                IsDisposed ||
                IsInitializingMatch ||
                !Match.IsActive ||
                Match.IsResolving ||
                !finalization.RequiresDeckExhaustionVictory ||
                !finalization.ReleasedMatchResolution ||
                !finalization.Commitment.IsFinalized ||
                !ReferenceEquals(
                    finalization.Commitment.Match,
                    Match) ||
                !ReferenceEquals(
                    SpecialCards.ActiveCommitment,
                    finalization.Commitment) ||
                !ReferenceEquals(
                    finalization.Commitment.Finalization,
                    finalization) ||
                finalization.TurnNumber !=
                    Match.TurnNumber ||
                finalization.RoundNumber !=
                    Match.RoundNumber)
            {
                return Reject();
            }

            if (HasPendingBeginDrawVictory ||
                HasPendingCleanupExchangeVictory ||
                HasPendingNowOrNeverResolution)
            {
                return Reject();
            }

            if (!Match.TryGetPlayer(
                    finalization.PlayerId,
                    out PlayerState affectedPlayer) ||
                !finalization.EffectResolution.HasValue)
            {
                return Reject();
            }

            DrawSequenceResult draw =
                finalization.EffectResolution.Value
                    .DrawResult;

            if (draw == null || !draw.IsDefeated)
            {
                return Reject();
            }

            ResourceTransactionResult? fatalTransaction =
                null;

            foreach (DeckRefreshResult refresh in
                     draw.RefreshResults)
            {
                if (!refresh.IsDefeated ||
                    !refresh.ResourceResult.HasValue)
                {
                    continue;
                }

                if (fatalTransaction.HasValue)
                {
                    return Reject();
                }

                fatalTransaction =
                    refresh.ResourceResult.Value;
            }

            if (!fatalTransaction.HasValue)
            {
                return Reject();
            }

            ResourceTransactionResult transaction =
                fatalTransaction.Value;

            if (!transaction.Success ||
                !transaction.IsDefeated ||
                transaction.OwnerId !=
                    affectedPlayer.PlayerId ||
                transaction.Type !=
                    ResourceTransactionType.DeckExhaustion)
            {
                return Reject();
            }

            if (HasPendingResourceVictory &&
                (!ReferenceEquals(
                    pendingResourceVictoryPlayer,
                    affectedPlayer) ||
                 !pendingResourceVictoryTransaction.HasValue ||
                 !pendingResourceVictoryTransaction.Value
                     .Equals(transaction) ||
                 pendingResourceVictoryTurnNumber !=
                    Match.TurnNumber ||
                 pendingResourceVictoryPhase !=
                    Match.CurrentPhase))
            {
                return Reject();
            }

            bool previousExecutingState =
                isExecutingCommand;

            isExecutingCommand = true;

            try
            {
                return DispatchResourceVictory(
                    affectedPlayer,
                    transaction);
            }
            finally
            {
                isExecutingCommand =
                    previousExecutingState;
            }
        }
    }
}