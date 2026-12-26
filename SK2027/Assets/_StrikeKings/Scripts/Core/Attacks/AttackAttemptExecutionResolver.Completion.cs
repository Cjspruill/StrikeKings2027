using System;

namespace StrikeKings.Core
{
    public sealed partial class AttackAttemptExecutionResolver
    {
        internal AttackAttemptResolutionResult TryComplete(
            AttackChain chain,
            AttackAttemptExecution execution,
            AttackDefenseReaction defenseReaction =
                AttackDefenseReaction.None,
            int effectDamageModifier = 0,
            bool halveDamage = false,
            bool authorizedBiteDown = false)
        {
            AttackAttemptResolutionResult Finish(
                AttackAttemptResolutionOutcome outcome,
                AttackResult result = null,
                AttackContactEvaluation? contact = null,
                AttackDamageResolutionResult? damage = null)
            {
                return new AttackAttemptResolutionResult(
                    outcome,
                    result,
                    contact,
                    damage);
            }

            if (execution == null ||
                execution.Context == null ||
                execution.Accuracy == null)
            {
                return Finish(
                    AttackAttemptResolutionOutcome.InvalidExecution);
            }

            if (execution.CompletionClaimed)
            {
                return Finish(
                    AttackAttemptResolutionOutcome.CompletionAlreadyClaimed);
            }

            AttackContext context = execution.Context;

            if (!ValidateLiveContext(
                chain,
                context,
                out PlayerState attacker))
            {
                return Finish(
                    AttackAttemptResolutionOutcome.StaleExecution);
            }

            PlayerState defender =
                Match.GetPlayer(context.DefenderId);

            AttackContactEvaluation contactEvaluation;

            try
            {
                contactEvaluation =
                    AttackContactEvaluator.Evaluate(
                        execution.Accuracy,
                        defenseReaction);
            }
            catch (ArgumentException)
            {
                return Finish(
                    AttackAttemptResolutionOutcome.InvalidReaction);
            }

            FinisherQualificationEvaluation finisher =
                FinisherQualificationEvaluator.Evaluate(
                    chain,
                    context,
                    execution.Link,
                    contactEvaluation.ContactType,
                    execution.TierSubstitutionAuthorized);

            if (finisher.Outcome ==
                    FinisherQualificationOutcome.InvalidContext ||
                finisher.Outcome ==
                    FinisherQualificationOutcome.InvalidContact)
            {
                return Finish(
                    AttackAttemptResolutionOutcome
                        .FinisherEvaluationRejected,
                    contact: contactEvaluation);
            }

            int fighterDamageModifier =
                attacker.AbilityResolver
                    .GetOrdinaryAttackDamageModifier();

            int flatDamageModifier = checked(
                fighterDamageModifier + effectDamageModifier);

            if (!execution.TryClaimCompletion())
            {
                return Finish(
                    AttackAttemptResolutionOutcome.CompletionAlreadyClaimed);
            }

            if (execution.CostAuthorization.RequiresDeferredPayment)
            {
                if (!execution.CostResolver.TryCompleteDeferredPayment(
                    contactEvaluation.ContactType))
                {
                    return Finish(
                        AttackAttemptResolutionOutcome.CostRejected,
                        contact: contactEvaluation);
                }
            }

            if (!execution.IsPaymentFinalized ||
                !execution.CostTransaction.HasValue ||
                !execution.CostAuthorization.AuthorizedCost.HasValue)
            {
                return Finish(
                    AttackAttemptResolutionOutcome.CostRejected,
                    contact: contactEvaluation);
            }

            AttackDamageResolutionResult damage =
                DamageResolver.Resolve(
                    defender.ResourceResolver,
                    context.Definition.Damage,
                    contactEvaluation.ContactType,
                    flatDamageModifier,
                    halveDamage,
                    contactEvaluation.DamageReductionType,
                    authorizedBiteDown);

            if (!damage.Success)
            {
                return Finish(
                    AttackAttemptResolutionOutcome.DamageRejected,
                    contact: contactEvaluation,
                    damage: damage);
            }

            var result = new AttackResult(
                context,
                execution.Link,
                execution.CostAuthorization.AuthorizedCost.Value,
                execution.CostTransaction.Value,
                contactEvaluation,
                damage,
                finisher);

            return Finish(
                AttackAttemptResolutionOutcome.Resolved,
                result,
                contactEvaluation,
                damage);
        }
    }
}