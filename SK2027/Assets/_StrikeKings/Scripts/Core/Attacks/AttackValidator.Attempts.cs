namespace StrikeKings.Core
{
    public sealed partial class AttackValidator
    {
        public AttackAttemptValidationResult ValidateCommittedAttempt(
            AttackChain chain,
            int effectCostModifier = 0,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            AttackAttemptValidationResult Finish(
                AttackValidationOutcome outcome,
                CardInstance card = null,
                AttackLinkEvaluation? link = null,
                AttackEnergyCostEvaluation? cost = null)
            {
                int? attemptIndex =
                    chain != null && chain.HasPendingAttempt
                        ? chain.ResolvedAttemptCount
                        : (int?)null;

                return new AttackAttemptValidationResult(
                    outcome,
                    chain?.SequenceId,
                    attemptIndex,
                    chain?.CurrentSelection,
                    card,
                    link,
                    cost);
            }

            if (chain == null)
            {
                return Finish(
                    AttackValidationOutcome.MissingChain);
            }

            if (!Match.IsActive)
            {
                return Finish(
                    AttackValidationOutcome.MatchInactive);
            }

            if (Match.CurrentPhase != MatchPhase.Attack)
            {
                return Finish(
                    AttackValidationOutcome.IncorrectPhase);
            }

            if (!Match.IsResolving)
            {
                return Finish(
                    AttackValidationOutcome.ResolutionNotActive);
            }

            if (!chain.IsActive || !chain.HasPendingAttempt)
            {
                return Finish(
                    AttackValidationOutcome.NoPendingAttempt);
            }

            if (chain.TurnNumber != Match.TurnNumber ||
                chain.RoundNumber != Match.RoundNumber)
            {
                return Finish(
                    AttackValidationOutcome.StaleAttackSequence);
            }

            if (!Match.TryGetPlayer(
                chain.AttackerId,
                out PlayerState attacker))
            {
                return Finish(
                    AttackValidationOutcome.UnknownAttacker);
            }

            if (!Match.TryGetPlayer(
                chain.DefenderId,
                out _))
            {
                return Finish(
                    AttackValidationOutcome.UnknownDefender);
            }

            if (chain.AttackerId == chain.DefenderId)
            {
                return Finish(
                    AttackValidationOutcome.SelfTarget);
            }

            if (!phaseManager.TurnManager.IsPlayerTurn(
                chain.AttackerId))
            {
                return Finish(
                    AttackValidationOutcome.AttackerNotActivePlayer);
            }

            if (!phaseManager.TurnManager.AreParticipantsAvailable())
            {
                return Finish(
                    AttackValidationOutcome.ParticipantUnavailable);
            }

            if (!phaseManager.TurnManager.IsCurrentTurnInitialized)
            {
                return Finish(
                    AttackValidationOutcome.TurnUninitialized);
            }

            AttackSelection selection = chain.CurrentSelection;

            int instanceId = selection.CardInstanceId;

            if (!Match.ZoneManager.TryGetZone(
                instanceId,
                out CardZone zone))
            {
                return Finish(
                    AttackValidationOutcome.UnknownCard);
            }

            CardInstance card =
                Match.ZoneManager.GetCard(instanceId);

            if (card.OwnerId != chain.AttackerId)
            {
                return Finish(
                    AttackValidationOutcome.WrongCardOwner,
                    card);
            }

            if (card.CardType != CardType.Attack ||
                !(card.Definition is AttackCardData definition))
            {
                return Finish(
                    AttackValidationOutcome.InvalidCardType,
                    card);
            }

            if (zone != CardZone.CommittedAttack)
            {
                return Finish(
                    AttackValidationOutcome.CardNotCommitted,
                    card);
            }

            AttackLinkEvaluation linkEvaluation =
                AttackLinkEvaluator.Evaluate(
                    chain,
                    burnOutActive,
                    stunnedActive);

            bool printedTierEligible =
                definition.IsEligibleForTier(
                    selection.AssignedTier);

            if (!selection.RequestsTierSubstitution)
            {
                if (!printedTierEligible)
                {
                    return Finish(
                        AttackValidationOutcome.IneligibleAttackTier,
                        card,
                        linkEvaluation);
                }
            }
            else
            {
                if (printedTierEligible)
                {
                    return Finish(
                        AttackValidationOutcome.UnnecessaryTierSubstitution,
                        card,
                        linkEvaluation);
                }

                bool isFinalLink =
                    chain.ResolvedAttemptCount > 0 &&
                    chain.ResolvedAttemptCount ==
                        chain.Sequence.Count - 1;

                if (!isFinalLink)
                {
                    return Finish(
                        AttackValidationOutcome.InvalidSubstitutionPosition,
                        card,
                        linkEvaluation);
                }

                if (!attacker.AbilityResolver
                    .CanResolveAttackTierSubstitution())
                {
                    return Finish(
                        AttackValidationOutcome.TierSubstitutionUnavailable,
                        card,
                        linkEvaluation);
                }

                if (!linkEvaluation.IsLinked)
                {
                    return Finish(
                        AttackValidationOutcome.SubstitutionCannotCompleteChain,
                        card,
                        linkEvaluation);
                }
            }

            AttackEnergyCostEvaluation costEvaluation =
                AttackEnergyCostEvaluator.Evaluate(
                    definition.EnergyCost,
                    attacker.Energy.AvailableEnergy,
                    attacker.AbilityResolver
                        .GetOrdinaryAttackEnergyCostModifier(),
                    effectCostModifier);

            if (!costEvaluation.CanAfford)
            {
                return Finish(
                    AttackValidationOutcome.InsufficientAttemptEnergy,
                    card,
                    linkEvaluation,
                    costEvaluation);
            }

            return Finish(
                AttackValidationOutcome.Valid,
                card,
                linkEvaluation,
                costEvaluation);
        }
    }
}