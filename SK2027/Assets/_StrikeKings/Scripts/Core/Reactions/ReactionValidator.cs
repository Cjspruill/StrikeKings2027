using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal sealed class ReactionValidator
    {
        private readonly MatchController controller;

        // Array.Empty already supplies a shared immutable zero-length array.
        // No class-owned static field or lifecycle cleanup is needed.
        private static IReadOnlyList<ReactionChoice> NoChoices =>
            Array.Empty<ReactionChoice>();

        internal ReactionValidator(
            MatchController controller)
        {
            this.controller = controller ??
                throw new ArgumentNullException(
                    nameof(controller));
        }

        internal IReadOnlyList<ReactionChoice>
            GetEligibleChoices(
                ReactionOpportunityContext context)
        {
            if (!CanEvaluate(context))
            {
                return NoChoices;
            }

            PlayerState player =
                controller.Match.GetPlayer(
                    context.AuthorizedPlayerId);

            var choices =
                new List<ReactionChoice>();

            foreach (CardInstance card in
                     player.Cards.Hand.GetCards())
            {
                if (!(card.Definition
                    is SpecialCardData definition) ||
                    card.CardType != CardType.Special)
                {
                    continue;
                }

                if (definition.SpecialType ==
                    SpecialType.FightOrFlight)
                {
                    AddIfEligible(
                        context,
                        card.InstanceId,
                        FightOrFlightChoice.Fight,
                        choices);

                    AddIfEligible(
                        context,
                        card.InstanceId,
                        FightOrFlightChoice.Flight,
                        choices);
                }
                else
                {
                    AddIfEligible(
                        context,
                        card.InstanceId,
                        FightOrFlightChoice.None,
                        choices);
                }
            }

            return choices.Count == 0
                ? NoChoices
                : choices.AsReadOnly();
        }

        internal bool TryValidateChoice(
            ReactionOpportunityContext context,
            ReactionChoice choice,
            out EffectData definition)
        {
            definition = null;

            if (!choice.IsValid ||
                !CanEvaluate(context))
            {
                return false;
            }

            SpecialActivationValidationResult validation;

            if (context.IsLiveAttack)
            {
                validation =
                    controller.SpecialCards
                        .ValidateLiveAttackActivationForCommitment(
                            context.AuthorizedPlayerId,
                            choice.CardInstanceId,
                            context.TurnNumber,
                            context.RoundNumber,
                            context.Timing,
                            context.Session,
                            context.AttemptIndex.Value,
                            context.Execution,
                            context.Attack,
                            choice.Choice);
            }
            else
            {
                validation =
                    controller.SpecialCards
                        .ValidateOpenPhaseActivationForCommitment(
                            context.AuthorizedPlayerId,
                            choice.CardInstanceId,
                            context.TurnNumber,
                            context.RoundNumber,
                            context.Timing,
                            choice.Choice);
            }

            if (!validation.IsEligibleForCommitment ||
                validation.Definition == null)
            {
                return false;
            }

            if (!controller.SpecialCards
                    .CanCommitValidatedReaction(
                        validation,
                        ownsMatchResolution:
                            !context.IsLiveAttack,
                        session: context.Session,
                        execution: context.Execution))
            {
                return false;
            }

            return controller.TryGetSpecialEffectDefinition(
                validation.Definition.SpecialType,
                choice.Choice,
                out definition);
        }

        internal bool TryValidateSelection(
            ReactionOpportunityContext context,
            ReactionWindow window,
            int expectedWindowId,
            int playerId,
            ReactionChoice choice,
            out EffectData definition)
        {
            definition = null;

            if (context == null ||
                window == null ||
                window.WindowId != expectedWindowId ||
                window.AuthorizedPlayerId != playerId ||
                window.State != ReactionWindowState.Claimed ||
                !context.MatchesWindow(window))
            {
                return false;
            }

            bool wasOffered = false;

            foreach (ReactionChoice eligible in
                     window.EligibleChoices)
            {
                if (eligible.Equals(choice))
                {
                    wasOffered = true;
                    break;
                }
            }

            if (!wasOffered)
            {
                return false;
            }

            return TryValidateChoice(
                context,
                choice,
                out definition);
        }

        private bool CanEvaluate(
            ReactionOpportunityContext context)
        {
            if (context == null ||
                controller.IsDisposed ||
                !context.MatchesCurrentMatch(
                    controller.Match) ||
                !controller.HasEffectDefinitions ||
                controller.HasPendingVictory ||
                controller.SpecialCards.HasActiveCommitment ||
                controller.SpecialCards.IsCommittingSpecial ||
                controller.SpecialCards.IsExecutingSpecial ||
                controller.Attacks.IsDeclaringSequence ||
                controller.Attacks.IsExecutingAttemptOperation)
            {
                return false;
            }

            if (controller.Match.IsResolving !=
                context.IsLiveAttack)
            {
                return false;
            }

            if (!controller.Match.TryGetPlayer(
                    context.AuthorizedPlayerId,
                    out PlayerState player) ||
                player.IsDisposed ||
                !player.IsActive ||
                player.Cards.IsDisposed)
            {
                return false;
            }

            return true;
        }

        private void AddIfEligible(
            ReactionOpportunityContext context,
            int cardInstanceId,
            FightOrFlightChoice option,
            List<ReactionChoice> choices)
        {
            var choice = new ReactionChoice(
                cardInstanceId,
                option);

            if (TryValidateChoice(
                    context,
                    choice,
                    out _))
            {
                choices.Add(choice);
            }
        }
    }
}
