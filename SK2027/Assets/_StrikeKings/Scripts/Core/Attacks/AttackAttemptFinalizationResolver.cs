using System;

namespace StrikeKings.Core
{
    public sealed class AttackAttemptFinalizationResolver
    {
        public MatchState Match { get; }

        public AttackAttemptFinalizationResolver(MatchState match)
        {
            Match = match ??
                throw new ArgumentNullException(nameof(match));
        }

        internal AttackAttemptFinalizationResult TryFinalize(
            AttackChain chain,
            AttackResult attack)
        {
            AttackAttemptFinalizationResult Finish(
                AttackAttemptFinalizationOutcome outcome,
                int? closedChainId = null)
            {
                return new AttackAttemptFinalizationResult(
                    outcome,
                    attack,
                    chain?.Status ?? AttackSequenceStatus.None,
                    chain?.ResolvedAttemptCount ?? 0,
                    chain?.RemainingAttemptCount ?? 0,
                    closedChainId);
            }

            if (attack == null)
            {
                return Finish(
                    AttackAttemptFinalizationOutcome.InvalidResult);
            }

            if (!Match.IsActive ||
                !Match.IsResolving ||
                Match.CurrentPhase != MatchPhase.Attack ||
                !Match.HasCommittedAttackThisTurn)
            {
                return Finish(
                    AttackAttemptFinalizationOutcome.InvalidMatchContext);
            }

            AttackContext context = attack.Context;

            if (!MatchesCurrentAttempt(chain, attack))
            {
                return Finish(
                    AttackAttemptFinalizationOutcome.StaleAttempt);
            }

            int cardId = context.Card.InstanceId;

            if (!Match.ZoneManager.TryGetZone(
                    cardId,
                    out CardZone zone) ||
                zone != CardZone.Resolving ||
                !ReferenceEquals(
                    Match.ZoneManager.GetCard(cardId),
                    context.Card))
            {
                return Finish(
                    AttackAttemptFinalizationOutcome.CardNotResolving);
            }

            int resolvingCardCount =
                Match.PlayerOne.GetZoneCount(CardZone.Resolving) +
                Match.PlayerTwo.GetZoneCount(CardZone.Resolving);

            if (resolvingCardCount != 1)
            {
                return Finish(
                    AttackAttemptFinalizationOutcome.OtherResolutionPending);
            }

            int? previousChainId = chain.ActiveChainId;

            var requests = new[]
            {
                new CardTransferRequest(
                    cardId,
                    CardZone.Resolving,
                    CardZone.DiscardPile)
            };

            bool transferred =
                Match.ZoneManager.TryTransferCards(
                    requests,
                    () =>
                    {
                        if (!chain.TryRecordAttempt(
                            cardId,
                            attack.ContactType,
                            attack.IsLinked))
                        {
                            throw new InvalidOperationException(
                                "Unable to record the validated attack attempt.");
                        }
                    },
                    GameplayEventType.CardDiscarded);

            if (!transferred)
            {
                return Finish(
                    AttackAttemptFinalizationOutcome.TransferRejected);
            }

            Match.ZoneManager.ReportGameplayCard(
                GameplayEventType.CardResolved, context.Card);

            int? closedChainId =
                previousChainId.HasValue &&
                !chain.HasActiveChain
                    ? previousChainId
                    : null;

            return Finish(
                AttackAttemptFinalizationOutcome.Finalized,
                closedChainId);
        }

        private bool MatchesCurrentAttempt(
            AttackChain chain,
            AttackResult attack)
        {
            if (chain == null ||
                !chain.IsActive ||
                !chain.HasPendingAttempt)
            {
                return false;
            }

            AttackContext context = attack.Context;

            if (context.SequenceId !=
                    Match.LastAttackCommitmentTurnNumber ||
                context.TurnNumber != Match.TurnNumber ||
                context.RoundNumber != Match.RoundNumber ||
                context.AttackerId != Match.ActivePlayerId ||
                chain.SequenceId != context.SequenceId ||
                chain.AttackerId != context.AttackerId ||
                chain.DefenderId != context.DefenderId ||
                chain.TurnNumber != context.TurnNumber ||
                chain.RoundNumber != context.RoundNumber ||
                chain.ResolvedAttemptCount != context.AttemptIndex ||
                chain.ActiveChainId != context.ChainId ||
                !ReferenceEquals(chain.Sequence, context.Sequence) ||
                !ReferenceEquals(
                    chain.CurrentSelection,
                    context.Selection))
            {
                return false;
            }

            return chain.CanRecordAttempt(
                attack.CardInstanceId,
                attack.ContactType,
                attack.IsLinked);
        }
    }
}
