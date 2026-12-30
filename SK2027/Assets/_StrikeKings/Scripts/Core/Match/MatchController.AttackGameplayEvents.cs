using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private bool CanPublishAttackGameplayEvents =>
            !IsDisposed && Match.IsActive;

        private void PublishAttackSequenceDeclared(AttackChainResolutionSession session)
        {
            if (!CanPublishAttackGameplayEvents)
                return;

            AttackChain chain = session.Chain;
            PublishAttackRecord(GameplayEventType.AttackSequenceDeclared,
                chain.AttackerId, chain.DefenderId, chain.TurnNumber, chain.RoundNumber,
                new AttackSequenceGameplayEventPayload(chain.SequenceId,
                    chain.Sequence.Count, 0, 0));
        }

        private void PublishAttackAttemptStarted(AttackAttemptExecution execution)
        {
            if (!CanPublishAttackGameplayEvents)
                return;

            // Deferred cost is zero until contact supplies the actual payment.
            PublishAttemptRecord(GameplayEventType.AttackAttempted,
                execution.Context, execution.Accuracy,
                execution.CostTransaction?.EnergySpent ?? 0);

            PublishCommittedAttackStartAbility(execution);
            PublishRepeatableAttackEffectTriggers(execution);
        }

        private void PublishAttackContactResolved(AttackResult attack)
        {
            if (!CanPublishAttackGameplayEvents)
                return;

            // Blocked contact counts as landed; forced and rolled misses count as missed.
            PublishAttemptRecord(
                attack.IsContact ? GameplayEventType.AttackLanded : GameplayEventType.AttackMissed,
                attack.Context, attack.Accuracy, attack.EnergySpent);

            // Submitted damage is the resolved, int-bounded transaction amount;
            // actual loss can differ on overkill or defeat prevention.
            if (attack.Damage.WasDamageCommitted)
            {
                AttackContext context = attack.Context;
                PublishAttackRecord(GameplayEventType.DamageApplied,
                    context.AttackerId, context.DefenderId,
                    context.TurnNumber, context.RoundNumber,
                    new DamageGameplayEventPayload(context.SequenceId,
                        context.AttemptIndex, GetAttackEventCardId(context.Card),
                        context.Card.InstanceId, attack.Damage.SubmittedDamage,
                        attack.DurabilityLost));
            }

            PublishCommittedAttackContactAbility(attack);

            if (attack.DefeatPrevented)
            {
                var defender = Match.GetPlayer(attack.DefenderId);
                var biteDown = defender.Effects.ActiveSpecial;
                var context = attack.Context;
                if (biteDown != null && biteDown.Special == SpecialType.BiteDown &&
                    context.ChainId.HasValue &&
                    biteDown.MatchesProtectedChain(context.DefenderId, context.TurnNumber,
                        context.RoundNumber, context.SequenceId, context.ChainId.Value))
                    defender.Effects.RecordGameplayEffectTrigger(biteDown);
            }
        }

        private void PublishAttackSequenceClosed(AttackChainResolutionSession session)
        {
            if (!CanPublishAttackGameplayEvents)
                return;

            AttackSequenceResolutionResult result = session.SequenceResult;
            AttackChain chain = session.Chain;

            // Cleanup already discarded every unresolved card. Preserve selection
            // order; never invent rolls or energy expenditure for unattempted cards.
            for (int index = result.FinalizedAttackCount; index < chain.Sequence.Count; index++)
            {
                CardInstance card = ZoneManager.GetCard(
                    chain.Sequence.Selections[index].CardInstanceId);
                AttackAttemptExecution execution = session.CurrentExecution;
                bool started = execution != null &&
                    execution.Context.AttemptIndex == index;
                int accuracy = started
                    ? execution.Accuracy.Threshold.EffectiveThreshold
                    : Math.Max(0, Math.Min(5, ((AttackCardData)card.Definition).Accuracy));

                PublishAttackRecord(GameplayEventType.AttackCanceled,
                    chain.AttackerId, chain.DefenderId, chain.TurnNumber, chain.RoundNumber,
                    new AttackGameplayEventPayload(chain.SequenceId, index,
                        GetAttackEventCardId(card), card.InstanceId, accuracy,
                        started ? execution.Accuracy.RawRoll : null,
                        started ? (execution.CostTransaction?.EnergySpent ?? 0) : 0));
            }

            PublishAttackRecord(
                result.IsInterrupted ? GameplayEventType.AttackSequenceInterrupted
                    : GameplayEventType.AttackSequenceCompleted,
                chain.AttackerId, chain.DefenderId, chain.TurnNumber, chain.RoundNumber,
                new AttackSequenceGameplayEventPayload(chain.SequenceId,
                    result.CommittedAttackCount, result.FinalizedAttackCount,
                    result.UnresolvedDiscardCount));
        }

        private void PublishAttemptRecord(GameplayEventType eventType,
            AttackContext context, AccuracyRollEvaluation accuracy, int energySpent)
        {
            PublishAttackRecord(eventType, context.AttackerId, context.DefenderId,
                context.TurnNumber, context.RoundNumber,
                new AttackGameplayEventPayload(context.SequenceId, context.AttemptIndex,
                    GetAttackEventCardId(context.Card), context.Card.InstanceId,
                    accuracy.Threshold.EffectiveThreshold, accuracy.RawRoll, energySpent));
        }

        private void PublishAttackRecord(GameplayEventType eventType,
            int attackerId, int defenderId, int turnNumber, int roundNumber,
            GameplayEventPayload payload)
        {
            PublishGameplayRecord(eventType, turnNumber: turnNumber, roundNumber: roundNumber,
                sourcePlayerIndex: GetGameplayEventPlayerIndex(Match.GetPlayer(attackerId)),
                targetPlayerIndex: GetGameplayEventPlayerIndex(Match.GetPlayer(defenderId)),
                payload: payload);
        }

        private static string GetAttackEventCardId(CardInstance card)
        {
            return string.IsNullOrWhiteSpace(card.CardId)
                ? "__missing_card_id__"
                : card.CardId;
        }
    }
}
