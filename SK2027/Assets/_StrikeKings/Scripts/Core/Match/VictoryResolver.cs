using System;

namespace StrikeKings.Core
{
    public sealed partial class VictoryResolver
    {
        public MatchState Match { get; }

        public VictoryResolver(
            MatchState match)
        {
            Match = match ??
                throw new ArgumentNullException(
                    nameof(match));
        }

        internal VictoryResolutionResult
            ResolveResourceVictory(
                PlayerState affectedPlayer,
                ResourceTransactionResult transactionResult)
        {
            VictoryResolutionResult Finish(
                VictoryResolutionOutcome outcome)
            {
                return new VictoryResolutionResult(
                    outcome);
            }

            if (!Match.IsActive)
            {
                return Finish(
                    VictoryResolutionOutcome.InvalidContext);
            }

            if (Match.IsResolving)
            {
                return Finish(
                    VictoryResolutionOutcome
                        .ResolutionInProgress);
            }

            if (!IsValidParticipantEvidence(
                affectedPlayer,
                transactionResult))
            {
                return Finish(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            if (!transactionResult.Success)
            {
                return Finish(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            VictoryReason reason =
                transactionResult.Type switch
                {
                    ResourceTransactionType.Damage =>
                        VictoryReason.DurabilityDepleted,

                    ResourceTransactionType.DeckExhaustion =>
                        VictoryReason.DeckExhaustion,

                    _ => VictoryReason.None
                };

            if (reason == VictoryReason.None)
            {
                return Finish(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            // A successful transaction does not
            // necessarily indicate a victory.
            if (!transactionResult.IsDefeated)
            {
                return Finish(
                    VictoryResolutionOutcome.NoVictory);
            }

            if (transactionResult.DefeatPrevented ||
                transactionResult.DurabilityBefore <= 0 ||
                transactionResult.DurabilityAfter != 0 ||

                !affectedPlayer.Durability.IsDefeated ||

                affectedPlayer.Durability.CurrentDurability != 0)
            {
                return Finish(
                    VictoryResolutionOutcome.InvalidEvidence);
            }

            PlayerState winner =
                Match.GetOpponent(
                    affectedPlayer.PlayerId);

            if (affectedPlayer.IsDisposed ||
                winner.IsDisposed ||
                !winner.IsActive)
            {
                return Finish(
                    VictoryResolutionOutcome.StateRejected);
            }

            if (HasUnresolvedCards())
            {
                return Finish(
                    VictoryResolutionOutcome
                        .ResolutionCleanupRequired);
            }

            if (!Match.TryCompleteMatch(
                winner.PlayerId,
                reason))
            {
                return Finish(
                    VictoryResolutionOutcome.StateRejected);
            }

            return new VictoryResolutionResult(
                VictoryResolutionOutcome.Completed,
                winner.PlayerId,
                affectedPlayer.PlayerId,
                reason);
        }

        private bool IsValidParticipantEvidence(
            PlayerState affectedPlayer,
            ResourceTransactionResult transactionResult)
        {
            if (affectedPlayer == null)
                return false;

            if (transactionResult.OwnerId !=
                affectedPlayer.PlayerId)
            {
                return false;
            }

            if (!Match.TryGetPlayer(
                affectedPlayer.PlayerId,
                out PlayerState participant))
            {
                return false;
            }

            return ReferenceEquals(
                participant,
                affectedPlayer);
        }

        private bool HasUnresolvedCards()
        {
            return HasUnresolvedCards(Match.PlayerOne) ||
                HasUnresolvedCards(Match.PlayerTwo);
        }

        private static bool HasUnresolvedCards(
            PlayerState player)
        {
            return player.GetZoneCount(
                    CardZone.CommittedAttack) > 0 ||

                player.GetZoneCount(
                    CardZone.Resolving) > 0;
        }
    }
}