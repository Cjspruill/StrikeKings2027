using System;

namespace StrikeKings.Core
{
    public static class DamageResolver
    {
        internal static AttackDamageResolutionResult Resolve(
            ResourceTransactionResolver defenderResources,
            int baseDamage,
            AttackContactType contactType,
            int flatDamageModifier = 0,
            bool halveDamage = false,
            AttackDamageReductionType reductionType =
                AttackDamageReductionType.None,
            bool authorizedBiteDown = false)
        {
            if (defenderResources == null)
            {
                throw new ArgumentNullException(
                    nameof(defenderResources));
            }

            AttackDamageMagnitudeEvaluation magnitude =
                AttackDamageMagnitudeEvaluator.Evaluate(
                    baseDamage,
                    flatDamageModifier,
                    halveDamage);

            AttackDefensiveDamageEvaluation evaluation =
                AttackDefensiveDamageEvaluator.Evaluate(
                    magnitude,
                    contactType,
                    reductionType);

            int durabilityBefore =
                defenderResources.CurrentDurability;

            if (!defenderResources.IsActive)
            {
                return new AttackDamageResolutionResult(
                    defenderResources.OwnerId,
                    evaluation,
                    AttackDamageResolutionOutcome.DefenderInactive,
                    0,
                    durabilityBefore,
                    durabilityBefore);
            }

            if (!evaluation.IsContact)
            {
                return new AttackDamageResolutionResult(
                    defenderResources.OwnerId,
                    evaluation,
                    AttackDamageResolutionOutcome.NoContact,
                    0,
                    durabilityBefore,
                    durabilityBefore);
            }

            if (evaluation.FinalDamage == 0)
            {
                return new AttackDamageResolutionResult(
                    defenderResources.OwnerId,
                    evaluation,
                    AttackDamageResolutionOutcome.NoDamage,
                    0,
                    durabilityBefore,
                    durabilityBefore);
            }

            int submittedDamage = (int)Math.Min(
                evaluation.FinalDamage,
                int.MaxValue);

            ResourceTransactionResult transaction =
                defenderResources.TryApplyDamage(
                    submittedDamage,
                    authorizedBiteDown);

            AttackDamageResolutionOutcome outcome =
                transaction.Success
                    ? AttackDamageResolutionOutcome.DamageApplied
                    : AttackDamageResolutionOutcome.TransactionRejected;

            return new AttackDamageResolutionResult(
                defenderResources.OwnerId,
                evaluation,
                outcome,
                submittedDamage,
                transaction.DurabilityBefore,
                transaction.DurabilityAfter,
                transaction);
        }
    }
}