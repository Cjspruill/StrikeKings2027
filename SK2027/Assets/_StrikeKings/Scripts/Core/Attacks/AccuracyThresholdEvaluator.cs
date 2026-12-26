using System;

namespace StrikeKings.Core
{
    public static class AccuracyThresholdEvaluator
    {
        public const int MinimumThreshold = 0;
        public const int MaximumThreshold = 5;

        public static AccuracyThresholdEvaluation Evaluate(
            int baseThreshold,
            int thresholdModifier = 0,
            AttackLinkEvaluation link = default)
        {
            if (baseThreshold < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(baseThreshold));
            }

            int linkModifier =
                link.AccuracyThresholdModifier;

            // Inherent zero always bypasses rolling,
            // regardless of threshold modifications.
            if (baseThreshold == 0)
            {
                return new AccuracyThresholdEvaluation(
                    baseThreshold,
                    thresholdModifier,
                    linkModifier,
                    0);
            }

            // Use long arithmetic to prevent overflow
            // before applying the approved limits.
            long modifiedThreshold =
                (long)baseThreshold +
                thresholdModifier +
                linkModifier;

            int effectiveThreshold = (int)Math.Min(
                MaximumThreshold,
                Math.Max(
                    MinimumThreshold,
                    modifiedThreshold));

            return new AccuracyThresholdEvaluation(
                baseThreshold,
                thresholdModifier,
                linkModifier,
                effectiveThreshold);
        }
    }
}