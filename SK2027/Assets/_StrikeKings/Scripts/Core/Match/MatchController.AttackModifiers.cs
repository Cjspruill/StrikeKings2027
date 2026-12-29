namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private bool TryGetLiveAttackModifiers(
            int attackerId,
            out AttackEffectModifiers modifiers)
        {
            modifiers = default;

            if (!Match.IsActive ||
                Match.ActivePlayerId != attackerId ||
                !Match.TryGetPlayer(
                    attackerId,
                    out PlayerState attacker))
            {
                return false;
            }

            if (attacker.IsDisposed ||
                !attacker.IsActive ||
                attacker.Effects.IsDisposed)
            {
                return false;
            }

            modifiers =
                ModifierResolver.EvaluateAttackModifiers(
                    attacker.Effects,
                    Match.TurnNumber,
                    Match.RoundNumber);

            return true;
        }

        private void ApplyLiveAttackCostAndLinkModifiers(
            int attackerId,
            ref int effectCostModifier,
            ref bool burnOutActive,
            ref bool stunnedActive)
        {
            if (!TryGetLiveAttackModifiers(
                attackerId,
                out AttackEffectModifiers modifiers))
            {
                return;
            }

            if (modifiers.EnergyCostModifier != 0)
            {
                effectCostModifier =
                    modifiers.EnergyCostModifier;
            }

            burnOutActive |= modifiers.BurnOutActive;

            stunnedActive |= modifiers.StunnedActive;
        }

        private EffectInstance ApplyLiveAttackAccuracyModifiers(
            int attackerId,
            ref int thresholdModifier,
            ref int effectRollModifier)
        {
            if (!TryGetLiveAttackModifiers(
                attackerId,
                out AttackEffectModifiers modifiers))
            {
                return null;
            }

            if (modifiers.AccuracyThresholdModifier != 0)
            {
                thresholdModifier =
                    modifiers.AccuracyThresholdModifier;
            }

            if (modifiers.AccuracyRollModifier != 0)
            {
                effectRollModifier =
                    modifiers.AccuracyRollModifier;
            }

            return modifiers.AccuracyRollBonusEffect;
        }

        private void ConsumeAppliedAccuracyEffect(
            AttackChainResolutionSession session,
            AttackChainBeginAttemptResult result,
            EffectInstance expectedEffect)
        {
            if (!result.Success ||
                expectedEffect == null ||
                result.Execution == null ||
                result.Execution.Accuracy == null ||
                !result.Execution.Accuracy.WasRolled)
            {
                return;
            }

            if (!Effects.TryConsumeAccuracyRollEffect(
                session,
                result.Execution,
                expectedEffect))
            {
                throw new System.InvalidOperationException(
                    "Unable to consume the applied " +
                    "accuracy effect.");
            }
        }
    }
}