using System;

namespace StrikeKings.Core
{
    internal static class GameplayEventPayloadValidator
    {
        internal static void Validate(
            GameplayEventType eventType,
            GameplayEventPayload payload)
        {
            switch (eventType)
            {
                // Match lifecycle

                case GameplayEventType.MatchStarted:
                    Require<MatchStartedGameplayEventPayload>(
                        payload);
                    break;

                case GameplayEventType.MatchCompleted:
                    Require<MatchCompletedGameplayEventPayload>(
                        payload);
                    break;

                case GameplayEventType.MatchAborted:
                    Require<MatchAbortedGameplayEventPayload>(
                        payload);
                    break;

                // Turn and round boundaries

                case GameplayEventType.TurnStarted:
                case GameplayEventType.TurnCompleted:
                case GameplayEventType.RoundStarted:
                case GameplayEventType.RoundCompleted:
                    RequireNoPayload(payload);
                    break;

                case GameplayEventType.PhaseChanged:
                    Require<PhaseChangedGameplayEventPayload>(
                        payload);
                    break;

                // Card lifecycle

                case GameplayEventType.CardDrawn:
                case GameplayEventType.CardPlayed:
                case GameplayEventType.CardDiscarded:
                case GameplayEventType.CardRetrieved:
                case GameplayEventType.CardResolved:
                    Require<CardGameplayEventPayload>(
                        payload);
                    break;

                case GameplayEventType.DeckRefreshed:
                    Require<DeckRefreshGameplayEventPayload>(
                        payload);
                    break;

                // Resources

                case GameplayEventType.EnergyGained:
                case GameplayEventType.DurabilityGained:
                    ValidateResource(payload, true);
                    break;

                case GameplayEventType.EnergySpent:
                case GameplayEventType.DurabilityLost:
                    ValidateResource(payload, false);
                    break;

                // Attack sequences

                case GameplayEventType.AttackSequenceDeclared:
                    {
                        var sequence =
                            Require<AttackSequenceGameplayEventPayload>(
                                payload);

                        if (sequence.ResolvedAttackCount != 0 ||
                            sequence.CanceledAttackCount != 0)
                        {
                            throw InvalidPayload(
                                "A declared sequence cannot contain " +
                                "resolved or canceled attacks.");
                        }

                        break;
                    }

                case GameplayEventType.AttackSequenceCompleted:
                    {
                        var sequence =
                            Require<AttackSequenceGameplayEventPayload>(
                                payload);

                        if (!sequence.IsFullyAccountedFor)
                        {
                            throw InvalidPayload(
                                "A completed sequence must account " +
                                "for every committed attack.");
                        }

                        break;
                    }

                case GameplayEventType.AttackSequenceInterrupted:
                    Require<AttackSequenceGameplayEventPayload>(
                        payload);
                    break;

                // Individual attacks

                case GameplayEventType.AttackAttempted:
                case GameplayEventType.AttackLanded:
                case GameplayEventType.AttackMissed:
                case GameplayEventType.AttackCanceled:
                    Require<AttackGameplayEventPayload>(
                        payload);
                    break;

                case GameplayEventType.DamageApplied:
                    Require<DamageGameplayEventPayload>(
                        payload);
                    break;

                // Effects

                case GameplayEventType.EffectApplied:
                case GameplayEventType.EffectRefreshed:
                case GameplayEventType.EffectTriggered:
                case GameplayEventType.EffectConsumed:
                case GameplayEventType.EffectExpired:
                case GameplayEventType.EffectRemoved:
                    Require<EffectGameplayEventPayload>(
                        payload);
                    break;

                // Reaction windows

                case GameplayEventType.ReactionWindowOffered:
                case GameplayEventType.ReactionWindowClaimed:
                case GameplayEventType.ReactionWindowDeclined:
                case GameplayEventType.ReactionWindowTimedOut:
                case GameplayEventType.ReactionWindowCanceled:
                    Require<ReactionWindowGameplayEventPayload>(
                        payload);
                    break;

                // Reaction selections

                case GameplayEventType.ReactionSubmitted:
                case GameplayEventType.ReactionResolved:
                    Require<ReactionGameplayEventPayload>(
                        payload);
                    break;

                // Fighter abilities

                case GameplayEventType.FighterAbilityTriggered:
                    Require<FighterAbilityGameplayEventPayload>(
                        payload);
                    break;

                // Now or Never

                case GameplayEventType.NowOrNeverAttempted:
                    Require<NowOrNeverGameplayEventPayload>(
                        payload);
                    break;

                case GameplayEventType.NowOrNeverSucceeded:
                    ValidateNowOrNeverOutcome(payload, true);
                    break;

                case GameplayEventType.NowOrNeverFailed:
                    ValidateNowOrNeverOutcome(payload, false);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(eventType));
            }
        }

        private static T Require<T>(
            GameplayEventPayload payload)
            where T : GameplayEventPayload
        {
            if (!(payload is T typedPayload))
            {
                throw InvalidPayload(
                    $"Event requires a {typeof(T).Name}.");
            }

            return typedPayload;
        }

        private static void RequireNoPayload(
            GameplayEventPayload payload)
        {
            if (payload != null)
            {
                throw InvalidPayload(
                    "This event does not accept a payload.");
            }
        }

        private static void ValidateResource(
            GameplayEventPayload payload,
            bool requiresIncrease)
        {
            var resource =
                Require<ResourceGameplayEventPayload>(
                    payload);

            if (requiresIncrease && !resource.IsIncrease)
            {
                throw InvalidPayload(
                    "Event requires a resource increase.");
            }

            if (!requiresIncrease && !resource.IsDecrease)
            {
                throw InvalidPayload(
                    "Event requires a resource decrease.");
            }
        }

        private static void ValidateNowOrNeverOutcome(
            GameplayEventPayload payload,
            bool requiresMatch)
        {
            var attempt =
                Require<NowOrNeverGameplayEventPayload>(
                    payload);

            if (!attempt.HasDiceResults)
            {
                throw InvalidPayload(
                    "A resolved attempt requires both dice results.");
            }

            if (attempt.DiceMatch != requiresMatch)
            {
                throw InvalidPayload(
                    "Dice results do not match the event outcome.");
            }
        }

        private static ArgumentException InvalidPayload(
            string message)
        {
            return new ArgumentException(
                message,
                "payload");
        }
    }
}