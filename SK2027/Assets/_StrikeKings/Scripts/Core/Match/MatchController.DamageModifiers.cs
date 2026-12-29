using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private void ApplyLiveAttackDamageModifiers(
            int attackerId,
            ref int effectDamageModifier,
            ref bool halveDamage,
            out EffectInstance damageBonus,
            out EffectInstance stagger)
        {
            damageBonus = null;
            stagger = null;

            if (!TryGetLiveAttackModifiers(
                attackerId,
                out AttackEffectModifiers modifiers))
            {
                return;
            }

            damageBonus =
                modifiers.DamageBonusEffect;

            stagger =
                modifiers.StaggerEffect;

            if (damageBonus == null &&
                stagger == null)
            {
                return;
            }

            effectDamageModifier =
                modifiers.FlatDamageModifier;

            halveDamage =
                modifiers.HalveDamage;
        }

        private void ConsumeAppliedDamageEffects(
            AttackChainResolutionSession session,
            AttackChainContactResult result,
            EffectInstance damageBonus,
            EffectInstance stagger)
        {
            if (!result.Success ||
                result.Attack == null ||
                (damageBonus == null && stagger == null))
            {
                return;
            }

            int expectedConsumptionCount =
                damageBonus != null ? 1 : 0;

            if (stagger != null &&
                result.Attack.IsContact)
            {
                expectedConsumptionCount++;
            }

            if (!Effects.TryConsumeResolvedAttackEffects(
                    session,
                    result.Attack,
                    damageBonus,
                    stagger,
                    out int consumedCount) ||
                consumedCount != expectedConsumptionCount)
            {
                throw new InvalidOperationException(
                    "Unable to consume the applied " +
                    "damage effects.");
            }
        }
    }
}