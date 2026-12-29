using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class SpecialCardResolver
    {
        internal SpecialActivationValidationResult
            ValidateOpenPhaseActivationForCommitment(
                int playerId,
                int cardInstanceId,
                int expectedTurnNumber,
                int expectedRoundNumber,
                SpecialActivationTiming timing,
                FightOrFlightChoice choice =
                    FightOrFlightChoice.None)
        {
            return ValidateSpecialPrerequisites(
                ValidateOpenPhaseActivation(
                    playerId,
                    cardInstanceId,
                    expectedTurnNumber,
                    expectedRoundNumber,
                    timing,
                    choice));
        }

        internal SpecialActivationValidationResult
            ValidateLiveAttackActivationForCommitment(
                int playerId,
                int cardInstanceId,
                int expectedTurnNumber,
                int expectedRoundNumber,
                SpecialActivationTiming timing,
                AttackChainResolutionSession expectedSession,
                int expectedAttemptIndex,
                AttackAttemptExecution expectedExecution = null,
                AttackResult expectedAttack = null,
                FightOrFlightChoice choice =
                    FightOrFlightChoice.None)
        {
            return ValidateSpecialPrerequisites(
                ValidateLiveAttackActivation(
                    playerId,
                    cardInstanceId,
                    expectedTurnNumber,
                    expectedRoundNumber,
                    timing,
                    expectedSession,
                    expectedAttemptIndex,
                    expectedExecution,
                    expectedAttack,
                    choice));
        }

        private SpecialActivationValidationResult
            ValidateSpecialPrerequisites(
                SpecialActivationValidationResult validation)
        {
            if (!validation.IsEligibleForPrerequisiteValidation)
            {
                return validation;
            }

            SpecialActivationValidationResult Finish(
                SpecialActivationValidationOutcome outcome)
            {
                return new SpecialActivationValidationResult(
                    outcome,
                    validation.PlayerId,
                    validation.CardInstanceId,
                    validation.TurnNumber,
                    validation.RoundNumber,
                    validation.Choice,
                    validation.Card,
                    validation.RemainingAllowance,
                    validation.Timing,
                    validation.SequenceId,
                    validation.AttemptIndex);
            }

            if (effects.IsResolvingResourceEffect ||
                effects.IsResolvingCardEffect ||
                Match.ZoneManager.IsPublishingChanges ||
                Match.PlayerOne.ResourceResolver.IsResolvingTransaction ||
                Match.PlayerTwo.ResourceResolver.IsResolvingTransaction)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .OperationInProgress);
            }

            PlayerState owner =
                Match.GetPlayer(validation.PlayerId);

            SpecialActivationValidationOutcome outcome =
                validation.Definition.SpecialType switch
                {
                    SpecialType.DeepBreath =>
                        ValidateDeepBreathPrerequisites(owner),

                    SpecialType.FightOrFlight
                        when validation.Choice ==
                            FightOrFlightChoice.Flight =>
                                ValidateFlightPrerequisites(owner),

                    SpecialType.DigDeep =>
                        owner.CardOperations
                            .CanBeginEffectCardOperation()
                                ? SpecialActivationValidationOutcome
                                    .EligibleForCommitment
                                : SpecialActivationValidationOutcome
                                    .CardOperationUnavailable,

                    SpecialType.SecondWind =>
                        owner.Durability.IsAtMaximum
                            ? SpecialActivationValidationOutcome
                                .DurabilityAtMaximum
                            : SpecialActivationValidationOutcome
                                .EligibleForCommitment,

                    _ =>
                        SpecialActivationValidationOutcome
                            .EligibleForCommitment
                };

            return Finish(outcome);
        }

        private SpecialActivationValidationOutcome
            ValidateDeepBreathPrerequisites(
                PlayerState owner)
        {
            var modifiers =
                ModifierResolver.EvaluateTurnModifiers(
                    owner.Effects,
                    Match.ActivePlayer.PlayerId,
                    Match.TurnNumber,
                    Match.RoundNumber);

            if (modifiers.BaseEnergyPlacementAllowance <= 0)
            {
                return SpecialActivationValidationOutcome
                    .EnergyPlacementPrevented;
            }

            if (owner.Energy.IsFull)
            {
                return SpecialActivationValidationOutcome
                    .EnergyCapacityFull;
            }

            // A new Deep Breath replaces or refreshes the
            // existing Special. It does not stack.
            int prospectiveAllowance =
                modifiers.BaseEnergyPlacementAllowance + 1;

            if (owner.Energy.EnergyPlacedThisTurn >=
                prospectiveAllowance)
            {
                return SpecialActivationValidationOutcome
                    .EnergyPlacementAllowanceExhausted;
            }

            bool hasEnergyCard = false;

            foreach (CardInstance card in
                     owner.Cards.Hand.GetCards())
            {
                if (card.CardType != CardType.Energy)
                {
                    continue;
                }

                hasEnergyCard = true;

                var requests = new[]
                {
                    new CardTransferRequest(
                        card.InstanceId,
                        CardZone.Hand,
                        CardZone.Energy)
                };

                if (owner.ZoneManager.CanTransferCards(
                    requests))
                {
                    return SpecialActivationValidationOutcome
                        .EligibleForCommitment;
                }
            }

            return hasEnergyCard
                ? SpecialActivationValidationOutcome
                    .CardOperationUnavailable
                : SpecialActivationValidationOutcome
                    .EnergyCardRequired;
        }

        private static SpecialActivationValidationOutcome
            ValidateFlightPrerequisites(
                PlayerState owner)
        {
            if (!owner.CardOperations
                .CanBeginEffectCardOperation())
            {
                return SpecialActivationValidationOutcome
                    .CardOperationUnavailable;
            }

            var candidates =
                new List<CardInstance>(
                    owner.Cards.Discard.GetCards(
                        CardType.Energy));

            if (candidates.Count == 0)
            {
                return SpecialActivationValidationOutcome
                    .NoDiscardedEnergy;
            }

            candidates.Sort((a, b) =>
                a.InstanceId.CompareTo(b.InstanceId));

            int retrieveCount =
                Math.Min(2, candidates.Count);

            var requests =
                new List<CardTransferRequest>();

            for (int i = 0; i < retrieveCount; i++)
            {
                CardInstance card = candidates[i];

                if (!owner.Cards.DiscardRetrieval
                    .CanRetrieveCard(
                        card.InstanceId,
                        DrawPolicy.Unrestricted))
                {
                    return SpecialActivationValidationOutcome
                        .CardOperationUnavailable;
                }

                requests.Add(
                    new CardTransferRequest(
                        card.InstanceId,
                        CardZone.DiscardPile,
                        CardZone.Hand));
            }

            return owner.ZoneManager.CanTransferCards(requests)
                ? SpecialActivationValidationOutcome
                    .EligibleForCommitment
                : SpecialActivationValidationOutcome
                    .CardOperationUnavailable;
        }
    }
}