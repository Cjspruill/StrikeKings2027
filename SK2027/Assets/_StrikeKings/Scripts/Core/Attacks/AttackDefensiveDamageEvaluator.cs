using System;

namespace StrikeKings.Core
{
    public static class AttackDefensiveDamageEvaluator
    {
        public const int BlockReduction = 5;
        public const int PerfectBlockReduction = 10;

        public static AttackDefensiveDamageEvaluation Evaluate(
            AttackDamageMagnitudeEvaluation magnitude,
            AttackContactType contactType,
            AttackDamageReductionType reductionType =
                AttackDamageReductionType.None)
        {
            ValidateContactType(contactType);

            int defensiveReduction =
                GetDefensiveReduction(reductionType);

            ValidateCompatibility(contactType, reductionType);

            bool isContact =
                contactType == AttackContactType.Contact ||
                contactType == AttackContactType.Blocked;

            long appliedReduction = isContact
                ? Math.Min(
                    magnitude.DamageBeforeDefense,
                    defensiveReduction)
                : 0L;

            long finalDamage = isContact
                ? magnitude.DamageBeforeDefense - appliedReduction
                : 0L;

            return new AttackDefensiveDamageEvaluation(
                magnitude,
                contactType,
                reductionType,
                defensiveReduction,
                appliedReduction,
                finalDamage);
        }

        private static void ValidateContactType(
            AttackContactType contactType)
        {
            switch (contactType)
            {
                case AttackContactType.Miss:
                case AttackContactType.ForcedMiss:
                case AttackContactType.Contact:
                case AttackContactType.Blocked:
                    return;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(contactType));
            }
        }

        private static int GetDefensiveReduction(
            AttackDamageReductionType reductionType)
        {
            switch (reductionType)
            {
                case AttackDamageReductionType.None:
                    return 0;

                case AttackDamageReductionType.Block:
                    return BlockReduction;

                case AttackDamageReductionType.PerfectBlock:
                    return PerfectBlockReduction;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(reductionType));
            }
        }

        private static void ValidateCompatibility(
            AttackContactType contactType,
            AttackDamageReductionType reductionType)
        {
            bool isBlocked =
                contactType == AttackContactType.Blocked;

            bool hasReduction =
                reductionType != AttackDamageReductionType.None;

            if (isBlocked != hasReduction)
            {
                throw new ArgumentException(
                    "Defensive damage reduction requires a blocked " +
                    "attack, and a blocked attack requires a valid " +
                    "defensive reduction.",
                    nameof(reductionType));
            }
        }
    }
}