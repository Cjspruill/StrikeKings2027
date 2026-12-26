using System;

namespace StrikeKings.Core
{
    public static class AccuracyRollEvaluator
    {
        public static AccuracyRollEvaluation Evaluate(
            AccuracyThresholdEvaluation threshold,
            DiceRollResult roll = null,
            int rollModifier = 0)
        {
            if (threshold.EffectiveThreshold <
                AccuracyThresholdEvaluator.MinimumThreshold ||

                threshold.EffectiveThreshold >
                AccuracyThresholdEvaluator.MaximumThreshold)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(threshold));
            }

            if (threshold.BypassesRoll)
            {
                if (roll != null)
                {
                    throw new ArgumentException(
                        "An accuracy bypass must not " +
                        "receive a dice roll.",
                        nameof(roll));
                }

                return new AccuracyRollEvaluation(
                    threshold,
                    null,
                    rollModifier,
                    AccuracyRollOutcome.Bypassed);
            }

            if (roll == null)
            {
                throw new ArgumentNullException(
                    nameof(roll));
            }

            if (roll.IsDoubleRoll)
            {
                throw new ArgumentException(
                    "An ordinary accuracy check requires " +
                    "exactly one die.",
                    nameof(roll));
            }

            long modifiedRoll =
                (long)roll.FirstDie + rollModifier;

            AccuracyRollOutcome outcome =
                modifiedRoll >= threshold.EffectiveThreshold
                    ? AccuracyRollOutcome.Succeeded
                    : AccuracyRollOutcome.Failed;

            return new AccuracyRollEvaluation(
                threshold,
                roll,
                rollModifier,
                outcome);
        }
    }
}