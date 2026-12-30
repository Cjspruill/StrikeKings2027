using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class EffectController
    {
        private EffectInstance specialEffect;
        private EffectInstance finisherEffect;

        private readonly HashSet<int> acceptedInstanceIds =
            new HashSet<int>();

        public int OwnerId { get; }

        public EffectInstance ActiveSpecial =>
            GetActiveInstance(specialEffect);

        public EffectInstance ActiveFinisher =>
            GetActiveInstance(finisherEffect);

        public bool HasActiveSpecial =>
            ActiveSpecial != null;

        public bool HasActiveFinisher =>
            ActiveFinisher != null;

        public int ActiveEffectCount =>
            (HasActiveSpecial ? 1 : 0) +
            (HasActiveFinisher ? 1 : 0);

        public EffectController(int ownerId)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            OwnerId = ownerId;
        }

        public EffectInstance GetActiveEffect(
            EffectGroup group)
        {
            return group switch
            {
                EffectGroup.Special => ActiveSpecial,
                EffectGroup.Finisher => ActiveFinisher,
                _ => null
            };
        }

        internal EffectSlotChangeOutcome TryApplyEffect(
            EffectInstance instance)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!CanApplyEffect(instance))
            {
                return EffectSlotChangeOutcome.Rejected;
            }

            EffectInstance previous =
                GetActiveEffect(instance.Group);

            EffectSlotChangeOutcome outcome;

            if (previous == null)
            {
                outcome = EffectSlotChangeOutcome.Applied;
            }
            else
            {
                outcome = HasSameIdentity(previous, instance)
                    ? EffectSlotChangeOutcome.Refreshed
                    : EffectSlotChangeOutcome.Replaced;
            }

            if (!acceptedInstanceIds.Add(
                instance.InstanceId))
            {
                return EffectSlotChangeOutcome.Rejected;
            }

            if (previous != null)
            {
                previous.TryExpire();
            }

            switch (instance.Group)
            {
                case EffectGroup.Special:

                    specialEffect = instance;

                    break;

                case EffectGroup.Finisher:

                    finisherEffect = instance;

                    break;
            }

            // Refresh retires the old instance without treating it as an
            // explicit removal. A different replacement removes the old effect.
            if (previous != null)
            {
                if (outcome == EffectSlotChangeOutcome.Replaced)
                    PublishStoredGameplayEffect(GameplayEventType.EffectRemoved, previous);
                ForgetGameplayEffect(previous);
            }

            RememberGameplayEffect(instance);
            PublishStoredGameplayEffect(
                outcome == EffectSlotChangeOutcome.Refreshed
                    ? GameplayEventType.EffectRefreshed
                    : GameplayEventType.EffectApplied,
                instance);

            // Intimidate establishes its round-targeting restriction immediately.
            // Count the committed lock activation once, not every targeting query.
            if (instance.Special == SpecialType.Intimidate)
                RecordGameplayEffectTrigger(instance);

            return outcome;
        }

        private bool CanApplyEffect(
      EffectInstance instance)
        {
            return !IsDisposed &&
                   instance != null &&
                   instance.OwnerId == OwnerId &&
                   instance.IsActive &&
                   !instance.HasConsumedSingleUse &&
                   (
                       instance.Group == EffectGroup.Special ||
                       instance.Group == EffectGroup.Finisher
                   ) &&
                   !acceptedInstanceIds.Contains(
                       instance.InstanceId);
        }

        private static EffectInstance GetActiveInstance(
            EffectInstance instance)
        {
            return instance != null && instance.IsActive
                ? instance
                : null;
        }

        private static bool HasSameIdentity(
            EffectInstance first,
            EffectInstance second)
        {
            return first.Group == second.Group &&
                   first.Special == second.Special &&
                   first.Finisher == second.Finisher &&
                   first.Choice == second.Choice;
        }
    }
}
