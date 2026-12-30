namespace StrikeKings.Core
{
    public sealed partial class EffectController
    {
        internal EffectSlotChangeOutcome TryCommitImmediateEffect(
            int activationId,
            int sourcePlayerId,
            EffectData definition)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!CanCommitImmediateEffect(
                activationId,
                sourcePlayerId,
                definition))
            {
                return EffectSlotChangeOutcome.Rejected;
            }

            EffectInstance previous =
                GetStoredEffect(definition.Group);

            bool replacesActiveEffect =
                previous != null &&
                previous.IsActive;

            if (!acceptedInstanceIds.Add(activationId))
            {
                return EffectSlotChangeOutcome.Rejected;
            }

            if (previous != null)
            {
                TryRemoveEffect(previous);
            }

            PublishImmediateGameplayEffect(activationId, sourcePlayerId, definition);

            return replacesActiveEffect
                ? EffectSlotChangeOutcome.Replaced
                : EffectSlotChangeOutcome.Applied;
        }

        internal bool TryRemoveEffect(
            EffectInstance expectedInstance)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            return RemoveGameplayEffect(expectedInstance, GameplayEventType.EffectRemoved);
        }

        private bool RemoveGameplayEffect(
            EffectInstance expectedInstance,
            GameplayEventType eventType)
        {
            if (IsDisposed ||
     expectedInstance == null ||
     expectedInstance.OwnerId != OwnerId)
            {
                return false;
            }

            EffectInstance current =
                GetStoredEffect(expectedInstance.Group);

            if (!ReferenceEquals(
                current, expectedInstance))
            {
                return false;
            }

            switch (expectedInstance.Group)
            {
                case EffectGroup.Special:

                    specialEffect = null;

                    break;

                case EffectGroup.Finisher:

                    finisherEffect = null;

                    break;

                default:

                    return false;
            }

            bool expired = expectedInstance.TryExpire();

            if (expired)
                PublishStoredGameplayEffect(eventType, expectedInstance);
            ForgetGameplayEffect(expectedInstance);

            return true;
        }

        private bool CanCommitImmediateEffect(
     int activationId,
     int sourcePlayerId,
     EffectData definition)
        {
            if (IsDisposed ||
                activationId <= 0 ||
                sourcePlayerId < 0 ||
                definition == null ||
                !definition.IsValidDefinition ||
                !definition.IsImmediate ||
                acceptedInstanceIds.Contains(activationId))
            {
                return false;
            }

            return definition.Group switch
            {
                EffectGroup.Special =>
                    sourcePlayerId == OwnerId,

                EffectGroup.Finisher =>
                    sourcePlayerId != OwnerId,

                _ => false
            };
        }

        private EffectInstance GetStoredEffect(
            EffectGroup group)
        {
            return group switch
            {
                EffectGroup.Special => specialEffect,
                EffectGroup.Finisher => finisherEffect,
                _ => null
            };
        }
    }
}
