using System;

namespace StrikeKings.Core
{
    public sealed partial class ResourceTransactionResolver
    {
        internal bool IsResolvingTransaction =>
    isResolving;

        internal ResourceTransactionResult
            TryResolveEffectRecovery(
                int amount,
                Func<bool> commitEffect)
        {
            if (commitEffect == null)
            {
                throw new ArgumentNullException(
                    nameof(commitEffect));
            }

            return Execute(
                ResourceTransactionType.Recovery,
                () =>
                {
                    if (amount < 0 ||
                        !commitEffect())
                    {
                        return false;
                    }

                    durability.RestoreDurability(amount);

                    return true;
                });
        }

        internal ResourceTransactionResult
            TryResolveEffectEnergyDiscard(
                int maximumAmount,
                Func<bool> commitEffect)
        {
            if (commitEffect == null)
            {
                throw new ArgumentNullException(
                    nameof(commitEffect));
            }

            return Execute(
                ResourceTransactionType.EffectEnergyDiscard,
                () =>
                {
                    if (maximumAmount < 0)
                        return false;

                    var energyCards =
                        energy.GetEnergyCards();

                    int discardCount = Math.Min(
                        maximumAmount,
                        energyCards.Count);

                    if (discardCount == 0)
                    {
                        return commitEffect();
                    }

                    var requests =
                        new CardTransferRequest[discardCount];

                    for (int i = 0; i < discardCount; i++)
                    {
                        requests[i] = new CardTransferRequest(
                            energyCards[i].InstanceId,
                            CardZone.Energy,
                            CardZone.DiscardPile);
                    }

                    if (!energy.ZoneManager.CanTransferCards(
                        requests))
                    {
                        return false;
                    }

                    // The effect-slot commitment performs
                    // no card transfers or notifications.
                    if (!commitEffect())
                        return false;

                    return energy.ZoneManager
                        .TryTransferCards(requests, GameplayEventType.CardDiscarded);
                });
        }
    }
}
