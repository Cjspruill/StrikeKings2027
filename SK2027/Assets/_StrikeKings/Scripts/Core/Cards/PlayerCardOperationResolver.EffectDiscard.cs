using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class PlayerCardOperationResolver
    {
        internal EffectCardTransferResult TryResolveDazedDiscard(
            RandomService randomness,
            Func<bool> commitEffect)
        {
            if (randomness == null)
            {
                throw new ArgumentNullException(
                    nameof(randomness));
            }

            if (commitEffect == null)
            {
                throw new ArgumentNullException(
                    nameof(commitEffect));
            }

            EffectCardTransferResult Reject(
                PlayerCardOperationOutcome outcome)
            {
                return new EffectCardTransferResult(
                    OwnerId,
                    outcome);
            }

            PlayerCardOperationOutcome? blocked =
                GetOperationBlockReason();

            if (blocked.HasValue)
            {
                return Reject(blocked.Value);
            }

            if (player.Cards.DrawSequence.IsResolving ||
                player.ZoneManager.IsPublishingChanges ||
                player.ResourceResolver.IsResolvingTransaction)
            {
                return Reject(
                    PlayerCardOperationOutcome
                        .OperationInProgress);
            }

            isResolving = true;

            try
            {
                var candidates = new List<CardInstance>(
                    player.Cards.Hand.GetCards());

                candidates.Sort((a, b) =>
                    a.InstanceId.CompareTo(b.InstanceId));

                int discardCount = Math.Min(
                    2,
                    candidates.Count);

                var validationRequests =
                    new List<CardTransferRequest>();

                foreach (CardInstance candidate in candidates)
                {
                    validationRequests.Add(
                        new CardTransferRequest(
                            candidate.InstanceId,
                            CardZone.Hand,
                            CardZone.DiscardPile));
                }

                if (validationRequests.Count > 0 &&
                    !player.ZoneManager.CanTransferCards(
                        validationRequests))
                {
                    return Reject(
                        PlayerCardOperationOutcome
                            .TransactionRejected);
                }

                if (!commitEffect())
                {
                    return Reject(
                        PlayerCardOperationOutcome
                            .TransactionRejected);
                }

                var selected =
                    new List<CardInstance>();

                var requests =
                    new List<CardTransferRequest>();

                for (int i = 0; i < discardCount; i++)
                {
                    int index = candidates.Count == 1
                        ? 0
                        : randomness.NextGameplay(
                            0,
                            candidates.Count);

                    CardInstance card = candidates[index];

                    candidates.RemoveAt(index);

                    selected.Add(card);

                    requests.Add(
                        new CardTransferRequest(
                            card.InstanceId,
                            CardZone.Hand,
                            CardZone.DiscardPile));
                }

                if (requests.Count > 0 &&
                    !player.ZoneManager.TryTransferCards(
                        requests, GameplayEventType.CardDiscarded))
                {
                    return Reject(
                        PlayerCardOperationOutcome
                            .TransactionRejected);
                }

                return new EffectCardTransferResult(
                    OwnerId,
                    PlayerCardOperationOutcome.Completed,
                    selected);
            }
            finally
            {
                isResolving = false;
            }
        }
    }
}
