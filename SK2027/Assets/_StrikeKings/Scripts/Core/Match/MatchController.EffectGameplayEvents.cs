namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private void PublishCommittedEffect(GameplayEventType eventType,
            int sourcePlayerId, int ownerId, EffectGameplayEventPayload payload)
        {
            // Match-end cleanup happens before the terminal state transition.
            // Initialization, detached fixtures and post-terminal changes are excluded.
            if (IsDisposed || !Match.IsActive ||
                !Match.TryGetPlayer(sourcePlayerId, out PlayerState source) ||
                !Match.TryGetPlayer(ownerId, out PlayerState owner))
                return;

            PublishGameplayRecord(eventType,
                turnNumber: TurnNumber, roundNumber: RoundNumber,
                sourcePlayerIndex: GetGameplayEventPlayerIndex(source),
                targetPlayerIndex: GetGameplayEventPlayerIndex(owner),
                payload: payload);
        }

        private void PublishRepeatableAttackEffectTriggers(AttackAttemptExecution execution)
        {
            var context = execution.Context;
            var attacker = Match.GetPlayer(context.AttackerId);
            var effects = attacker.Effects;
            var modifiers = ModifierResolver.EvaluateAttackModifiers(effects,
                context.TurnNumber, context.RoundNumber);
            var special = effects.ActiveSpecial;
            var finisher = effects.ActiveFinisher;

            if (special != null && special.Special == SpecialType.Flow &&
                modifiers.EnergyCostModifier != 0 &&
                execution.CostAuthorization.Cost.EffectCostModifier == modifiers.EnergyCostModifier)
                effects.RecordGameplayEffectTrigger(special);

            if (special != null && special.Special == SpecialType.BurnOut &&
                modifiers.BurnOutActive && execution.Link.IsBurnOutLink)
                effects.RecordGameplayEffectTrigger(special);

            if (finisher != null && finisher.Finisher == FinisherType.Rocked &&
                modifiers.AccuracyThresholdModifier != 0 && execution.Accuracy.WasRolled &&
                execution.Accuracy.Threshold.ThresholdModifier == modifiers.AccuracyThresholdModifier)
                effects.RecordGameplayEffectTrigger(finisher);

            if (finisher != null && finisher.Finisher == FinisherType.Stunned &&
                modifiers.StunnedActive && execution.Link.Outcome == AttackLinkOutcome.Stunned)
                effects.RecordGameplayEffectTrigger(finisher);
        }
    }
}
