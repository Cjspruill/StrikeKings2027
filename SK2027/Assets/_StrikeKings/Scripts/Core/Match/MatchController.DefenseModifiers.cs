using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private bool TryApplyLiveDefenseModifiers(
            AttackChainResolutionSession session,
            AttackAttemptExecution execution,
            ref AttackDefenseReaction defenseReaction,
            ref bool authorizedBiteDown,
            out EffectInstance defenseEffect)
        {
            defenseEffect = null;

            if (!Effects.TryPrepareDefenseEffectModifiers(
                session,
                execution,
                out DefenseEffectModifiers modifiers))
            {
                return false;
            }

            if (!Match.TryGetPlayer(
                    execution.Context.DefenderId,
                    out PlayerState defender))
            {
                return false;
            }

            if (defender.Effects.ActiveSpecial != null ||
                modifiers.HasDefenseReaction ||
                modifiers.BiteDownAuthorized)
            {
                defenseReaction =
                    modifiers.Reaction;

                authorizedBiteDown =
                    modifiers.BiteDownAuthorized;
            }

            defenseEffect =
                modifiers.DefenseEffect;

            return true;
        }

        private void ConsumeAppliedDefenseEffect(
            AttackChainResolutionSession session,
            AttackChainContactResult result,
            EffectInstance defenseEffect)
        {
            if (!result.Success ||
                result.Attack == null ||
                defenseEffect == null)
            {
                return;
            }

            if (!Effects.TryConsumeResolvedDefenseEffect(
                session,
                result.Attack,
                defenseEffect))
            {
                throw new InvalidOperationException(
                    "Unable to consume the applied " +
                    "defensive effect.");
            }
        }
    }
}