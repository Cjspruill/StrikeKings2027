using System;

namespace StrikeKings.Core
{
    public static class AttackContactEvaluator
    {
        public static AttackContactEvaluation Evaluate(
            AccuracyRollEvaluation accuracy,
            AttackDefenseReaction reaction =
                AttackDefenseReaction.None)
        {
            if (accuracy == null)
            {
                throw new ArgumentNullException(
                    nameof(accuracy));
            }

            ValidateReaction(reaction);
            ValidateAccuracyOutcome(accuracy.Outcome);

            if (!accuracy.IsSuccessful)
            {
                if (reaction != AttackDefenseReaction.None)
                {
                    throw new ArgumentException(
                        "A failed accuracy attempt cannot have an " +
                        "applied post-accuracy defensive reaction.",
                        nameof(reaction));
                }

                return CreateEvaluation(
                    accuracy,
                    reaction,
                    AttackContactType.Miss);
            }

            switch (reaction)
            {
                case AttackDefenseReaction.None:
                    return CreateEvaluation(
                        accuracy,
                        reaction,
                        AttackContactType.Contact);

                case AttackDefenseReaction.Evade:
                case AttackDefenseReaction.SideStep:
                    return CreateEvaluation(
                        accuracy,
                        reaction,
                        AttackContactType.ForcedMiss);

                case AttackDefenseReaction.Block:
                    return CreateEvaluation(
                        accuracy,
                        reaction,
                        AttackContactType.Blocked,
                        AttackDamageReductionType.Block);

                case AttackDefenseReaction.PerfectBlock:
                    return CreateEvaluation(
                        accuracy,
                        reaction,
                        AttackContactType.Blocked,
                        AttackDamageReductionType.PerfectBlock);

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(reaction));
            }
        }

        private static AttackContactEvaluation CreateEvaluation(
            AccuracyRollEvaluation accuracy,
            AttackDefenseReaction reaction,
            AttackContactType contactType,
            AttackDamageReductionType reductionType =
                AttackDamageReductionType.None)
        {
            return new AttackContactEvaluation(
                accuracy,
                reaction,
                contactType,
                reductionType);
        }

        private static void ValidateReaction(
            AttackDefenseReaction reaction)
        {
            switch (reaction)
            {
                case AttackDefenseReaction.None:
                case AttackDefenseReaction.Evade:
                case AttackDefenseReaction.SideStep:
                case AttackDefenseReaction.Block:
                case AttackDefenseReaction.PerfectBlock:
                    return;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(reaction));
            }
        }

        private static void ValidateAccuracyOutcome(
            AccuracyRollOutcome outcome)
        {
            switch (outcome)
            {
                case AccuracyRollOutcome.Bypassed:
                case AccuracyRollOutcome.Succeeded:
                case AccuracyRollOutcome.Failed:
                    return;

                default:
                    throw new ArgumentException(
                        "Accuracy must have a resolved outcome.",
                        nameof(outcome));
            }
        }
    }
}