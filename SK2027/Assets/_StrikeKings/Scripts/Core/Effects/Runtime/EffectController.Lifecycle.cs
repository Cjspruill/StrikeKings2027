namespace StrikeKings.Core
{
    public sealed partial class EffectController
    {
        internal bool TryBindLifetimeTurn(
            EffectInstance expectedInstance,
            int affectedPlayerId,
            int turnNumber)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!OwnsActiveEffect(expectedInstance))
                return false;

            if (!expectedInstance.TryBindLifetimeTurn(
                affectedPlayerId,
                turnNumber))
                return false;

            // Binding the affected turn activates these ongoing restrictions.
            // Legal-action evaluation itself must not produce history.
            if (expectedInstance.Finisher == FinisherType.Drained ||
                expectedInstance.Finisher == FinisherType.Paralyzed ||
                expectedInstance.Finisher == FinisherType.Confused)
                RecordGameplayEffectTrigger(expectedInstance);

            return true;
        }

        internal bool TryBindCurrentAttack(
            EffectInstance expectedInstance,
            int defenderId,
            int turnNumber,
            int sequenceId,
            int attemptIndex)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!OwnsActiveEffect(expectedInstance))
                return false;

            return expectedInstance.TryBindCurrentAttack(
                defenderId,
                turnNumber,
                sequenceId,
                attemptIndex);
        }

        internal bool TryBindProtectedChain(
            EffectInstance expectedInstance,
            int defenderId,
            int turnNumber,
            int roundNumber,
            int sequenceId,
            int chainId)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!OwnsActiveEffect(expectedInstance))
                return false;

            return expectedInstance.TryBindProtectedChain(
                defenderId,
                turnNumber,
                roundNumber,
                sequenceId,
                chainId);
        }

        internal bool TryConsumeSingleUse(
            EffectInstance expectedInstance)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!OwnsActiveEffect(expectedInstance))
                return false;

            if (!expectedInstance.TryConsumeSingleUse())
                return false;

            PublishConsumedGameplayEffect(expectedInstance);
            return true;
        }

        internal EffectExpirationResult ExpireAtBoundary(
            EffectExpirationContext context)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!context.IsValid)
            {
                return new EffectExpirationResult(context);
            }

            EffectInstance special = ActiveSpecial;
            EffectInstance finisher = ActiveFinisher;

            bool expireSpecial =
                EffectExpirationEvaluator.ShouldExpire(
                    special, context);

            bool expireFinisher =
                EffectExpirationEvaluator.ShouldExpire(
                    finisher, context);

            EffectInstance expiredSpecial = null;
            EffectInstance expiredFinisher = null;

            if (expireSpecial &&
                RemoveGameplayEffect(special, GameplayEventType.EffectExpired))
            {
                expiredSpecial = special;
            }

            if (expireFinisher &&
                RemoveGameplayEffect(finisher, GameplayEventType.EffectExpired))
            {
                expiredFinisher = finisher;
            }

            return new EffectExpirationResult(
                context,
                expiredSpecial,
                expiredFinisher);
        }

        private bool OwnsActiveEffect(
            EffectInstance expectedInstance)
        {
            if (expectedInstance == null ||
                !expectedInstance.IsActive ||
                expectedInstance.OwnerId != OwnerId)
            {
                return false;
            }

            return ReferenceEquals(
                GetActiveEffect(expectedInstance.Group),
                expectedInstance);
        }

        internal bool TryConsumeDefenseUse(
    EffectInstance expectedInstance)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (!OwnsActiveEffect(expectedInstance))
                return false;

            if (!expectedInstance.TryConsumeDefenseUse())
                return false;

            PublishConsumedGameplayEffect(expectedInstance);
            return true;
        }
    }
}
