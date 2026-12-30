using System;
using UnityEngine;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class ResourceTransactionResolver
    {
        private readonly FighterAbilityResolver abilityResolver;
        private readonly EnergySystem energy;
        private readonly DurabilitySystem durability;
        internal CardZoneManager ZoneManager =>
    energy.ZoneManager;

        internal int AvailableEnergy =>
            energy.AvailableEnergy;

        internal int CurrentDurability =>
            durability.CurrentDurability;

        internal int OrdinaryAttackEnergyCostModifier =>
    abilityResolver.GetOrdinaryAttackEnergyCostModifier();

        internal bool PreservesEnergyOnOrdinaryAttackMiss =>
            abilityResolver.PreservesEnergyOnOrdinaryAttackMiss();

        internal bool IsActive =>
            durability.IsActive;


        private bool isResolving;

        public int OwnerId => abilityResolver.OwnerId;

        public event Action<ResourceTransactionResult>
            OnResourceTransactionCommitted;

        public ResourceTransactionResolver(
      FighterAbilityResolver abilityResolver,
      EnergySystem energy,
      DurabilitySystem durability)
        {
            this.abilityResolver = abilityResolver ??
                throw new ArgumentNullException(
                    nameof(abilityResolver));

            this.energy = energy ??
                throw new ArgumentNullException(
                    nameof(energy));

            this.durability = durability ??
                throw new ArgumentNullException(
                    nameof(durability));

            if (abilityResolver.OwnerId != energy.OwnerId ||
                abilityResolver.OwnerId != durability.OwnerId)
            {
                throw new ArgumentException(
                    "Resource ownership must match fighter.");
            }
        }

        internal ResourceTransactionResult TryPlaceEnergy(
            int instanceId)
        {
            return Execute(
                ResourceTransactionType.EnergyPlacement,
                () => energy.TryPlaceEnergy(instanceId));
        }

        internal ResourceTransactionResult TrySpendEnergy(
            int amount)
        {
            return Execute(
                ResourceTransactionType.EnergyExpenditure,
                () => SpendEnergyInternal(amount));
        }
        internal ResourceTransactionResult TryResolveAttackCost(
            int effectiveCost,
            AttackContactType contactType)
        {
            return Execute(
                ResourceTransactionType.AttackCost,
                () =>
                {
                    if (!IsValidContactType(contactType))
                        return false;

                    if (!energy.CanAfford(effectiveCost))
                        return false;

                    bool isMiss =
                        contactType == AttackContactType.Miss ||
                        contactType == AttackContactType.ForcedMiss;

                    bool preservesEnergy =
                        abilityResolver
                            .PreservesEnergyOnOrdinaryAttackMiss();

                    if (preservesEnergy && isMiss)
                        return true;

                    return SpendEnergyInternal(effectiveCost);
                });
        }

        internal ResourceTransactionResult TryCommitOrdinaryAttackCost(
    int amount)
        {
            return Execute(
                ResourceTransactionType.AttackCost,
                () => SpendEnergyInternal(amount));
        }

        internal ResourceTransactionResult TryRecordAuthorizedAttackCostPreservation(
            AttackContactType contactType)
        {
            return Execute(
                ResourceTransactionType.AttackCost,
                () =>
                {
                    bool isMiss =
                        contactType == AttackContactType.Miss ||
                        contactType == AttackContactType.ForcedMiss;

                    return isMiss &&
                        abilityResolver
                            .PreservesEnergyOnOrdinaryAttackMiss();
                });
        }
        internal ResourceTransactionResult
            TrySpendNowOrNeverCost()
        {
            return Execute(
                ResourceTransactionType.NowOrNeverCost,
                () =>
                {
                    if (energy.AvailableEnergy < 2)
                        return false;

                    return SpendEnergyInternal(
                        energy.AvailableEnergy);
                });
        }

        internal ResourceTransactionResult TryApplyDamage(
            int amount,
            bool authorizedBiteDown = false)
        {
            bool defeatPrevented = false;

            return Execute(
                ResourceTransactionType.Damage,
                () =>
                {
                    if (amount < 0)
                        return false;

                    if (authorizedBiteDown &&
                        durability.MaxDurability < 5)
                    {
                        return false;
                    }

                    durability.ApplyDamage(amount);

                    if (durability.IsDefeatPending)
                    {
                        if (authorizedBiteDown)
                        {
                            defeatPrevented =
                                durability.TryPreventDefeat(5);
                        }

                        if (!defeatPrevented)
                        {
                            durability.TryFinalizeDefeat();
                        }
                    }

                    return true;
                },
                () => defeatPrevented);
        }

        internal ResourceTransactionResult
            TryRestoreDurability(int amount)
        {
            return Execute(
                ResourceTransactionType.Recovery,
                () =>
                {
                    if (amount < 0)
                        return false;

                    durability.RestoreDurability(amount);

                    return true;
                });
        }

        internal ResourceTransactionResult
            TryApplyDeckExhaustion()
        {
            return Execute(
                ResourceTransactionType.DeckExhaustion,
                () =>
                {
                    if (energy.AvailableEnergy > 0)
                    {
                        return SpendEnergyInternal(1);
                    }

                    durability.ApplyDamage(5);

                    if (durability.IsDefeatPending)
                    {
                        durability.TryFinalizeDefeat();
                    }

                    return true;
                });
        }

        internal ResourceTransactionResult TryResolveDeckRefresh(
    Action shuffleBeforeNotification)
        {
            if (shuffleBeforeNotification == null)
            {
                throw new ArgumentNullException(
                    nameof(shuffleBeforeNotification));
            }

            return Execute(
                ResourceTransactionType.DeckExhaustion,
                () =>
                {
                    CardZoneManager zones = energy.ZoneManager;

                    int deckCount = zones.GetZoneCount(
                        OwnerId,
                        CardZone.DrawPile);

                    var discardedCards = zones.GetCardsInZone(
                        OwnerId,
                        CardZone.DiscardPile);

                    var evaluation = DeckRefreshEvaluator.Evaluate(
                        1,
                        deckCount,
                        discardedCards.Count,
                        energy.AvailableEnergy,
                        durability.CurrentDurability);

                    if (!evaluation.CanRefresh)
                        return false;

                    var requests =
                        new List<CardTransferRequest>(
                            discardedCards.Count + 1);

                    foreach (CardInstance card in discardedCards)
                    {
                        requests.Add(
                            new CardTransferRequest(
                                card.InstanceId,
                                CardZone.DiscardPile,
                                CardZone.DrawPile));
                    }

                    if (evaluation.CostType ==
                        DeckRefreshCostType.Energy)
                    {
                        var energyCards =
                            energy.GetEnergyCards();

                        if (energyCards.Count == 0)
                            return false;

                        requests.Add(
                            new CardTransferRequest(
                                energyCards[0].InstanceId,
                                CardZone.Energy,
                                CardZone.DrawPile));

                        return zones.TryTransferCards(
                            requests,
                            shuffleBeforeNotification);
                    }

                    if (evaluation.CostType !=
                        DeckRefreshCostType.Durability)
                    {
                        return false;
                    }

                    if (requests.Count > 0 &&
     !zones.CanTransferCards(requests))
                    {
                        return false;
                    }

                    if (evaluation.WouldCauseDefeat ||
                        requests.Count == 0)
                    {
                        durability.ApplyDamage(
                            evaluation.CostAmount);

                        if (durability.IsDefeatPending)
                        {
                            durability.TryFinalizeDefeat();
                        }

                        return true;
                    }

                    return zones.TryTransferCards(
                        requests,
                        () =>
                        {
                            durability.ApplyDamage(
                                evaluation.CostAmount);

                            shuffleBeforeNotification();
                        });
                });
        }

        private bool SpendEnergyInternal(int amount)
        {
            if (!energy.CanAfford(amount))
                return false;

            if (amount == 0)
                return true;

            var availableCards =
                energy.GetEnergyCards();

            var requests =
                new CardTransferRequest[amount];

            for (int i = 0; i < amount; i++)
            {
                requests[i] = new CardTransferRequest(
                    availableCards[i].InstanceId,
                    CardZone.Energy,
                    CardZone.DiscardPile);
            }

            return energy.ZoneManager
                .TryTransferCards(requests, GameplayEventType.CardDiscarded);
        }

        private ResourceTransactionResult Execute(
            ResourceTransactionType type,
            Func<bool> operation,
            Func<bool> preventionResult = null)
        {
            int energyBefore = energy.AvailableEnergy;

            int durabilityBefore =
                durability.CurrentDurability;

            if (GameplayObserverMutationGuard.IsActive || isResolving || !durability.IsActive)
            {
                return CreateResult(
                    false,
                    type,
                    energyBefore,
                    durabilityBefore,
                    false);
            }

            isResolving = true;

            try
            {
                bool success = operation();

                bool prevented =
                    success &&
                    preventionResult != null &&
                    preventionResult();

                var result = CreateResult(
                    success,
                    type,
                    energyBefore,
                    durabilityBefore,
                    prevented);

                if (success)
                    PublishResult(result);

                return result;
            }
            finally
            {
                isResolving = false;
            }
        }

        private ResourceTransactionResult CreateResult(
            bool success,
            ResourceTransactionType type,
            int energyBefore,
            int durabilityBefore,
            bool defeatPrevented)
        {
            return new ResourceTransactionResult(
                success,
                type,
                OwnerId,
                energyBefore,
                energy.AvailableEnergy,
                durabilityBefore,
                durability.CurrentDurability,
                defeatPrevented,
                durability.IsDefeated);
        }

        private void PublishResult(
            ResourceTransactionResult result)
        {
            var handlers =
                OnResourceTransactionCommitted;

            if (handlers == null)
                return;

            foreach (Delegate subscriber in
                handlers.GetInvocationList())
            {
                try
                {
                    var callback =
                        (Action<ResourceTransactionResult>)
                            subscriber;

                    callback(result);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        private static bool IsValidContactType(
            AttackContactType contactType)
        {
            return contactType == AttackContactType.Miss ||
                   contactType ==
                       AttackContactType.ForcedMiss ||
                   contactType == AttackContactType.Contact ||
                   contactType == AttackContactType.Blocked;
        }
    }
}
