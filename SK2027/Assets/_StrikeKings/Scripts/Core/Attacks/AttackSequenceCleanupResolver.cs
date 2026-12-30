using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class AttackSequenceCleanupResolver
    {
        public MatchState Match { get; }

        public AttackSequenceCleanupResolver(MatchState match)
        {
            Match = match ??
                throw new ArgumentNullException(nameof(match));
        }

        internal AttackSequenceCleanupResult TryCleanup(
            AttackChain chain,
            AttackSequenceTerminationReason reason)
        {
            AttackSequenceCleanupResult Finish(
                AttackSequenceCleanupOutcome outcome,
                IReadOnlyList<int> discardedCards = null,
                int? closedChainId = null)
            {
                return new AttackSequenceCleanupResult(
                    outcome,
                    reason,
                    chain?.Status ?? AttackSequenceStatus.None,
                    chain?.ResolvedAttemptCount ?? 0,
                    discardedCards,
                    closedChainId);
            }

            if (!Match.IsActive ||
                !Match.IsResolving ||
                Match.CurrentPhase != MatchPhase.Attack ||
                !Match.HasCommittedAttackThisTurn)
            {
                return Finish(
                    AttackSequenceCleanupOutcome.InvalidMatchContext);
            }

            if (!MatchesCurrentSequence(chain))
            {
                return Finish(
                    AttackSequenceCleanupOutcome.StaleSequence);
            }

            if (!IsValidTerminationReason(chain, reason))
            {
                return Finish(
                    AttackSequenceCleanupOutcome.InvalidTerminationReason);
            }

            var requests = new List<CardTransferRequest>();

            var discardedIds = new List<int>();

            for (int i = chain.ResolvedAttemptCount;
                i < chain.Sequence.Count;
                i++)
            {
                int instanceId =
                    chain.Sequence.Selections[i].CardInstanceId;

                if (!Match.ZoneManager.TryGetZone(
                    instanceId,
                    out CardZone zone))
                {
                    return Finish(
                        AttackSequenceCleanupOutcome.InvalidUnresolvedCard);
                }

                CardInstance card =
                    Match.ZoneManager.GetCard(instanceId);

                bool isValidLocation =
                    zone == CardZone.CommittedAttack ||
                    (i == chain.ResolvedAttemptCount &&
                        zone == CardZone.Resolving);

                if (card.OwnerId != chain.AttackerId ||
                    card.CardType != CardType.Attack ||
                    !isValidLocation)
                {
                    return Finish(
                        AttackSequenceCleanupOutcome.InvalidUnresolvedCard);
                }

                requests.Add(
                    new CardTransferRequest(
                        instanceId,
                        zone,
                        CardZone.DiscardPile));

                discardedIds.Add(instanceId);
            }

            int unresolvedCardCount =
                GetUnresolvedCardCount(Match.PlayerOne) +
                GetUnresolvedCardCount(Match.PlayerTwo);

            if (unresolvedCardCount != requests.Count)
            {
                return Finish(
                    AttackSequenceCleanupOutcome.UnexpectedUnresolvedCards);
            }

            int? previousChainId = chain.ActiveChainId;

            void FinalizeSequenceState()
            {
                if (chain.IsActive && !chain.TryInterrupt())
                {
                    throw new InvalidOperationException(
                        "Unable to interrupt the validated attack sequence.");
                }
            }

            if (requests.Count > 0)
            {
                bool transferred =
                    Match.ZoneManager.TryTransferCards(
                        requests,
                        FinalizeSequenceState,
                        GameplayEventType.CardDiscarded);

                if (!transferred)
                {
                    return Finish(
                        AttackSequenceCleanupOutcome.TransferRejected);
                }
            }
            else
            {
                FinalizeSequenceState();
            }

            int? closedChainId =
                previousChainId.HasValue &&
                !chain.HasActiveChain
                    ? previousChainId
                    : null;

            var committedDiscardIds =
                Array.AsReadOnly(discardedIds.ToArray());

            if (!Match.TryEndResolution())
            {
                return Finish(
                    AttackSequenceCleanupOutcome.ResolutionReleaseRejected,
                    committedDiscardIds,
                    closedChainId);
            }

            return Finish(
                AttackSequenceCleanupOutcome.Cleaned,
                committedDiscardIds,
                closedChainId);
        }

        private bool MatchesCurrentSequence(AttackChain chain)
        {
            if (chain == null)
                return false;

            return chain.SequenceId ==
                    Match.LastAttackCommitmentTurnNumber &&
                chain.TurnNumber == Match.TurnNumber &&
                chain.RoundNumber == Match.RoundNumber &&
                chain.AttackerId == Match.ActivePlayerId &&
                chain.AttackerId != chain.DefenderId &&
                Match.ContainsPlayer(chain.AttackerId) &&
                Match.ContainsPlayer(chain.DefenderId);
        }

        private bool IsValidTerminationReason(
            AttackChain chain,
            AttackSequenceTerminationReason reason)
        {
            bool participantDefeated =
                Match.PlayerOne.IsDefeated ||
                Match.PlayerTwo.IsDefeated;

            if (participantDefeated)
            {
                return reason == AttackSequenceTerminationReason.Defeat &&
                    (chain.IsActive ||
                        chain.IsCompleted ||
                        chain.IsInterrupted);
            }

            switch (reason)
            {
                case AttackSequenceTerminationReason.Completed:
                    return chain.IsCompleted;

                case AttackSequenceTerminationReason.InsufficientEnergy:
                case AttackSequenceTerminationReason.ExplicitInterruption:
                case AttackSequenceTerminationReason.AttemptRejected:
                    return chain.IsActive || chain.IsInterrupted;

                default:
                    return false;
            }
        }

        private static int GetUnresolvedCardCount(PlayerState player)
        {
            return player.GetZoneCount(CardZone.CommittedAttack) +
                player.GetZoneCount(CardZone.Resolving);
        }
    }
}
