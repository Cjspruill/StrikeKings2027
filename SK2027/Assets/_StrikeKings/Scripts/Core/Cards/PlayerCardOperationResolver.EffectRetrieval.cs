using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class PlayerCardOperationResolver
    {
        internal EffectCardTransferResult
            TryResolveFlightRetrieval(
                Func<bool> commitEffect)
        {
            if (commitEffect == null)
            {
                throw new ArgumentNullException(
                    nameof(commitEffect));
            }

            EffectCardTransferResult Finish(
                PlayerCardOperationOutcome outcome,
                IReadOnlyList<CardInstance> cards = null)
            {
                return new EffectCardTransferResult(
                    OwnerId,
                    outcome,
                    cards);
            }

            var blockReason =
                GetOperationBlockReason();

            if (blockReason.HasValue)
                return Finish(blockReason.Value);

            if (player.ZoneManager.IsPublishingChanges ||
                player.ResourceResolver.IsResolvingTransaction ||
                player.Cards.DrawSequence.IsResolving)
            {
                return Finish(
                    PlayerCardOperationOutcome
                        .OperationInProgress);
            }

            isResolving = true;

            try
            {
                var eligibleCards =
                    player.Cards.Discard.GetCards(
                        CardType.Energy);

                int retrievalCount =
                    Math.Min(2, eligibleCards.Count);

                if (retrievalCount == 0)
                {
                    return Finish(
                        PlayerCardOperationOutcome
                            .CardsUnavailable);
                }

                var selectedCards =
                    new List<CardInstance>(
                        retrievalCount);

                var requests =
                    new CardTransferRequest[
                        retrievalCount];

                for (int i = 0; i < retrievalCount; i++)
                {
                    CardInstance card = eligibleCards[i];

                    if (!player.Cards.DiscardRetrieval
                        .CanRetrieveCard(
                            card.InstanceId,
                            DrawPolicy.Unrestricted))
                    {
                        return Finish(
                            PlayerCardOperationOutcome
                                .TransactionRejected);
                    }

                    selectedCards.Add(card);

                    requests[i] =
                        new CardTransferRequest(
                            card.InstanceId,
                            CardZone.DiscardPile,
                            CardZone.Hand);
                }

                if (!player.ZoneManager.CanTransferCards(
                    requests))
                {
                    return Finish(
                        PlayerCardOperationOutcome
                            .TransactionRejected);
                }

                if (!commitEffect())
                {
                    return Finish(
                        PlayerCardOperationOutcome
                            .TransactionRejected);
                }

                if (!player.ZoneManager.TryTransferCards(
                    requests, GameplayEventType.CardRetrieved))
                {
                    return Finish(
                        PlayerCardOperationOutcome
                            .TransactionRejected);
                }

                return Finish(
                    PlayerCardOperationOutcome.Completed,
                    selectedCards);
            }
            finally
            {
                isResolving = false;
            }
        }
    }
}
