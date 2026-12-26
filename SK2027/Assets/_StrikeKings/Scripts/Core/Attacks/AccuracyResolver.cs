using System;

namespace StrikeKings.Core
{
    public sealed class AccuracyResolver
    {
        private readonly DiceService dice;

        public AccuracyResolver(DiceService dice)
        {
            this.dice = dice ??
                throw new ArgumentNullException(nameof(dice));
        }

        internal AccuracyRollEvaluation Resolve(
            int baseThreshold,
            int thresholdModifier = 0,
            AttackLinkEvaluation link = default,
            int rollModifier = 0)
        {
            AccuracyThresholdEvaluation threshold =
                AccuracyThresholdEvaluator.Evaluate(
                    baseThreshold,
                    thresholdModifier,
                    link);

            DiceRollResult roll = threshold.BypassesRoll
                ? null
                : dice.RollD6();

            return AccuracyRollEvaluator.Evaluate(
                threshold,
                roll,
                rollModifier);
        }
    }
}