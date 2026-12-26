using System;

namespace StrikeKings.Core
{
    public static class AttackDamageMagnitudeEvaluator
    {
        public const int MinimumDamagingHit = 1;

        public static AttackDamageMagnitudeEvaluation Evaluate(
            int baseDamage,
            int flatDamageModifier = 0,
            bool halveDamage = false)
        {
            if (baseDamage < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(baseDamage));
            }

            long damageAfterFlatModifiers = Math.Max(
                0L,
                (long)baseDamage + flatDamageModifier);

            long damageAfterMultiplier = halveDamage
                ? damageAfterFlatModifiers / 2
                : damageAfterFlatModifiers;

            long damageBeforeDefense = damageAfterFlatModifiers > 0
                ? Math.Max(
                    MinimumDamagingHit,
                    damageAfterMultiplier)
                : 0L;

            return new AttackDamageMagnitudeEvaluation(
                baseDamage,
                flatDamageModifier,
                halveDamage,
                damageAfterFlatModifiers,
                damageAfterMultiplier,
                damageBeforeDefense);
        }
    }
}