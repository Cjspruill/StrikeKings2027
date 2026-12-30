using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class EffectController
    {
        internal event Action<GameplayEventType, int, int, EffectGameplayEventPayload>
            OnGameplayEffectCommitted;

        // Retain the exact activation payload until the instance leaves its slot.
        // Gameplay does not read this metadata.
        private readonly Dictionary<EffectInstance, EffectGameplayEventPayload>
            gameplayEffectPayloads = new Dictionary<EffectInstance, EffectGameplayEventPayload>();

        private CardInstance gameplaySourceCard;

        // Only the validated Special/Finisher execution paths supply provenance.
        // Restoration in finally prevents attribution to later independent effects.
        internal EffectResolutionResult WithGameplaySourceCard(
            CardInstance card, Func<EffectResolutionResult> resolve)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            CardInstance previous = gameplaySourceCard;
            gameplaySourceCard = card;
            try
            {
                return resolve();
            }
            finally
            {
                gameplaySourceCard = previous;
            }
        }

        private void RememberGameplayEffect(EffectInstance instance)
        {
            gameplayEffectPayloads[instance] = CreateGameplayEffectPayload(
                instance.Definition, instance.InstanceId, instance.SourcePlayerId);
        }

        private void ForgetGameplayEffect(EffectInstance instance)
        {
            gameplayEffectPayloads.Remove(instance);
        }

        private void PublishStoredGameplayEffect(GameplayEventType type, EffectInstance instance)
        {
            if (!gameplayEffectPayloads.TryGetValue(instance, out var payload))
                return;

            OnGameplayEffectCommitted?.Invoke(type, instance.SourcePlayerId, OwnerId, payload);
        }

        private void PublishImmediateGameplayEffect(
            int activationId, int sourcePlayerId, EffectData definition)
        {
            var payload = CreateGameplayEffectPayload(definition, activationId, sourcePlayerId);
            OnGameplayEffectCommitted?.Invoke(
                GameplayEventType.EffectTriggered, sourcePlayerId, OwnerId, payload);
        }

        private void PublishConsumedGameplayEffect(EffectInstance instance)
        {
            PublishStoredGameplayEffect(GameplayEventType.EffectTriggered, instance);
            PublishStoredGameplayEffect(GameplayEventType.EffectConsumed, instance);
        }

        // Used only by committed behavior paths, never by modifier projections.
        internal void RecordGameplayEffectTrigger(EffectInstance instance)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (OwnsActiveEffect(instance))
                PublishStoredGameplayEffect(GameplayEventType.EffectTriggered, instance);
        }

        private EffectGameplayEventPayload CreateGameplayEffectPayload(
            EffectData definition, int activationId, int sourcePlayerId)
        {
            // EffectData has no serialized catalog id; use group-qualified
            // enum identity, including the Fight/Flight choice.
            string effectId = definition.Group == EffectGroup.Special
                ? "Special:" + definition.Special
                : "Finisher:" + definition.Finisher;
            if (definition.Special == SpecialType.FightOrFlight)
                effectId += ":" + definition.Choice;

            CardInstance card = gameplaySourceCard;
            bool hasMatchingSource = card != null && card.OwnerId == sourcePlayerId &&
                ((definition.Group == EffectGroup.Special &&
                    card.Definition is SpecialCardData special &&
                    special.SpecialType == definition.Special) ||
                 (definition.Group == EffectGroup.Finisher &&
                    card.Definition is AttackCardData attack &&
                    attack.FinisherType == definition.Finisher));

            if (!hasMatchingSource)
                return new EffectGameplayEventPayload(effectId, activationId);

            string cardId = string.IsNullOrWhiteSpace(card.CardId)
                ? "__missing_card_id__" : card.CardId;
            return new EffectGameplayEventPayload(effectId, activationId, cardId, card.InstanceId);
        }
    }
}
