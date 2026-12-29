namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        internal bool TryPrepareDefenseEffectModifiers(
            AttackChainResolutionSession session,
            AttackAttemptExecution expectedExecution,
            out DefenseEffectModifiers modifiers)
        {
            modifiers = default;

            if (session == null ||
                expectedExecution == null ||
                session.State !=
                    AttackChainResolutionState.AwaitingContact ||
                !ReferenceEquals(
                    session.CurrentExecution,
                    expectedExecution) ||
                expectedExecution.CompletionClaimed ||
                expectedExecution.Accuracy == null ||
                !TryValidateSingleUseContext(
                    session,
                    expectedExecution.Context,
                    out _))
            {
                return false;
            }

            AttackContext context =
                expectedExecution.Context;

            if (!Match.TryGetPlayer(
                    context.DefenderId,
                    out PlayerState defender) ||
                !IsParticipantAvailable(defender))
            {
                return false;
            }

            EffectInstance special =
                defender.Effects.ActiveSpecial;

            if (special != null &&
                special.IsActive &&
                special.Special == SpecialType.BiteDown &&
                special.ActivationRoundNumber ==
                    context.RoundNumber &&
                !special.HasProtectedChain &&
                context.ChainId.HasValue)
            {
                if (!defender.Effects.TryBindProtectedChain(
                    special,
                    defender.PlayerId,
                    context.TurnNumber,
                    context.RoundNumber,
                    context.SequenceId,
                    context.ChainId.Value))
                {
                    return false;
                }
            }

            modifiers =
                ModifierResolver.EvaluateDefenseModifiers(
                    defender.Effects,
                    context.TurnNumber,
                    context.RoundNumber,
                    context.SequenceId,
                    context.AttemptIndex,
                    expectedExecution.Accuracy.IsSuccessful,
                    context.ChainId);

            return true;
        }

        internal bool TryConsumeResolvedDefenseEffect(
            AttackChainResolutionSession session,
            AttackResult expectedAttack,
            EffectInstance expectedDefense)
        {
            if (session == null ||
                expectedAttack == null ||
                expectedDefense == null ||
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
                    out _))
            {
                return false;
            }

            AttackContext context =
                expectedAttack.Context;

            if (!Match.TryGetPlayer(
                    context.DefenderId,
                    out PlayerState defender) ||
                !CanExpireParticipantEffects(defender))
            {
                return false;
            }

            DefenseEffectModifiers modifiers =
                ModifierResolver.EvaluateDefenseModifiers(
                    defender.Effects,
                    context.TurnNumber,
                    context.RoundNumber,
                    context.SequenceId,
                    context.AttemptIndex,
                    expectedAttack.Accuracy.IsSuccessful,
                    context.ChainId);

            if (!modifiers.HasDefenseReaction ||
                !ReferenceEquals(
                    modifiers.DefenseEffect,
                    expectedDefense) ||
                modifiers.Reaction !=
                    expectedAttack.Contact.DefenseReaction)
            {
                return false;
            }

            return defender.Effects.TryConsumeDefenseUse(
                expectedDefense);
        }
    }
}