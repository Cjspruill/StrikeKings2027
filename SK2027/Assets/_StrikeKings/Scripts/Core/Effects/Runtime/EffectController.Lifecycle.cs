namespace StrikeKings.Core
{
    public sealed partial class EffectController
    {
        internal bool TryBindLifetimeTurn(
            EffectInstance expectedInstance,
            int affectedPlayerId,
            int turnNumber)
        {
            if (!OwnsActiveEffect(expectedInstance))
                return false;

            return expectedInstance.TryBindLifetimeTurn(
                affectedPlayerId,
                turnNumber);
        }

        internal bool TryBindCurrentAttack(
            EffectInstance expectedInstance,
            int defenderId,
            int turnNumber,
            int sequenceId,
            int attemptIndex)
        {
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
            if (!OwnsActiveEffect(expectedInstance))
                return false;

            return expectedInstance.TryConsumeSingleUse();
        }

        internal EffectExpirationResult ExpireAtBoundary(
            EffectExpirationContext context)
        {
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
                TryRemoveEffect(special))
            {
                expiredSpecial = special;
            }

            if (expireFinisher &&
                TryRemoveEffect(finisher))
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
            if (!OwnsActiveEffect(expectedInstance))
                return false;

            return expectedInstance.TryConsumeDefenseUse();
        }
    }
}