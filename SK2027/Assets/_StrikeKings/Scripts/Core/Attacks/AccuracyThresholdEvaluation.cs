namespace StrikeKings.Core
{
    public readonly struct AccuracyThresholdEvaluation
    {
        public int BaseThreshold { get; }

        public int ThresholdModifier { get; }

        public int LinkModifier { get; }

        public int EffectiveThreshold { get; }

        public bool IsInherentZero =>
            BaseThreshold == 0;

        public bool BypassesRoll =>
            EffectiveThreshold == 0;

        internal AccuracyThresholdEvaluation(
            int baseThreshold,
            int thresholdModifier,
            int linkModifier,
            int effectiveThreshold)
        {
            BaseThreshold = baseThreshold;
            ThresholdModifier = thresholdModifier;
            LinkModifier = linkModifier;
            EffectiveThreshold = effectiveThreshold;
        }
    }
}