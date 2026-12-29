namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        internal bool TryConsumeAccuracyRollEffect(
            AttackChainResolutionSession session,
            AttackAttemptExecution expectedExecution,
            EffectInstance expectedEffect)
        {
            if (session == null ||
                expectedExecution == null ||
                expectedEffect == null ||
                session.State !=
                    AttackChainResolutionState.AwaitingContact ||
                !ReferenceEquals(
                    session.CurrentExecution,
                    expectedExecution) ||
                expectedExecution.CompletionClaimed ||
                !TryValidateSingleUseContext(
                    session,
                    expectedExecution.Context,
                    out PlayerState attacker))
            {
                return false;
            }

            AccuracyRollEvaluation accuracy =
                expectedExecution.Accuracy;

            if (accuracy == null ||
                !accuracy.WasRolled)
            {
                return false;
            }

            var modifiers =
                ModifierResolver.EvaluateAttackModifiers(
                    attacker.Effects,
                    Match.TurnNumber,
                    Match.RoundNumber);

            if (!ReferenceEquals(
                modifiers.AccuracyRollBonusEffect,
                expectedEffect))
            {
                return false;
            }

            int fighterModifier =
                attacker.AbilityResolver
                    .GetOrdinaryAttackAccuracyModifier(
                        expectedExecution.Context.Definition.IsKick);

            int expectedModifier =
                fighterModifier +
                modifiers.AccuracyRollModifier;

            if (accuracy.AppliedRollModifier !=
                expectedModifier)
            {
                return false;
            }

            return attacker.Effects.TryConsumeSingleUse(
                expectedEffect);
        }

        internal bool TryConsumeResolvedAttackEffects(
            AttackChainResolutionSession session,
            AttackResult expectedAttack,
            EffectInstance expectedDamageBonus,
            EffectInstance expectedStagger,
            out int consumedCount)
        {
            consumedCount = 0;

            if (session == null ||
                expectedAttack == null ||
                session.State !=
                    AttackChainResolutionState.AwaitingFinalization ||
                session.CurrentExecution == null ||
                !session.CurrentExecution.CompletionClaimed ||
                !session.CurrentResolution.HasValue ||
                !session.CurrentResolution.Value.Success ||
                !ReferenceEquals(
                    session.CurrentResolution.Value.Result,
                    expectedAttack) ||
                !ReferenceEquals(
                    session.CurrentAttackResult,
                    expectedAttack) ||
                !ReferenceEquals(
                    session.CurrentExecution.Context,
                    expectedAttack.Context) ||
                !TryValidateSingleUseContext(
                    session,
                    expectedAttack.Context,
                    out PlayerState attacker))
            {
                return false;
            }

            var modifiers =
                ModifierResolver.EvaluateAttackModifiers(
                    attacker.Effects,
                    Match.TurnNumber,
                    Match.RoundNumber);

            if (!ReferenceEquals(
                    modifiers.DamageBonusEffect,
                    expectedDamageBonus) ||
                !ReferenceEquals(
                    modifiers.StaggerEffect,
                    expectedStagger))
            {
                return false;
            }

            int fighterDamageModifier =
                attacker.AbilityResolver
                    .GetOrdinaryAttackDamageModifier();

            int expectedDamageModifier =
                fighterDamageModifier +
                modifiers.FlatDamageModifier;

            AttackDamageMagnitudeEvaluation magnitude =
                expectedAttack.Damage.Evaluation.Magnitude;

            if (magnitude.FlatDamageModifier !=
                    expectedDamageModifier ||
                magnitude.IsHalved != modifiers.HalveDamage)
            {
                return false;
            }

            if (expectedDamageBonus != null)
            {
                if (!attacker.Effects.TryConsumeSingleUse(
                    expectedDamageBonus))
                {
                    return false;
                }

                consumedCount++;
            }

            if (expectedStagger != null &&
                expectedAttack.IsContact)
            {
                if (!attacker.Effects.TryConsumeSingleUse(
                    expectedStagger))
                {
                    return false;
                }

                consumedCount++;
            }

            return true;
        }

        private bool TryValidateSingleUseContext(
            AttackChainResolutionSession session,
            AttackContext context,
            out PlayerState attacker)
        {
            attacker = null;

            if (!TryValidateAttackExpirationSession(
                    session,
                    out _) ||
                !Match.IsResolving ||
                context == null)
            {
                return false;
            }

            AttackChain chain = session.Chain;

            if (context.AttackerId != chain.AttackerId ||
                context.DefenderId != chain.DefenderId ||
                context.TurnNumber != Match.TurnNumber ||
                context.RoundNumber != Match.RoundNumber ||
                context.SequenceId != chain.SequenceId ||
                context.ChainId != chain.ActiveChainId ||
                context.AttemptIndex !=
                    chain.ResolvedAttemptCount ||
                !ReferenceEquals(
                    context.Sequence,
                    chain.Sequence))
            {
                return false;
            }

            if (!Match.TryGetPlayer(
                    context.AttackerId,
                    out attacker) ||
                !IsParticipantAvailable(attacker))
            {
                return false;
            }

            return Match.ZoneManager.TryGetZone(
                       context.Card.InstanceId,
                       out CardZone zone) &&
                   zone == CardZone.Resolving &&
                   ReferenceEquals(
                       Match.ZoneManager.GetCard(
                           context.Card.InstanceId),
                       context.Card);
        }
    }
}