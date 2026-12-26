namespace StrikeKings.Core
{
    public readonly struct AttackLinkEvaluation
    {
        public AttackLinkOutcome Outcome { get; }

        public bool IsLinked =>
            Outcome == AttackLinkOutcome.StandardLink ||
            Outcome == AttackLinkOutcome.BurnOutLink;

        public bool IsBurnOutLink =>
            Outcome == AttackLinkOutcome.BurnOutLink;

        public int AccuracyThresholdModifier =>
            IsLinked ? -1 : 0;

        public bool ShouldCloseChain =>
            Outcome == AttackLinkOutcome.Stunned ||
            Outcome == AttackLinkOutcome.TierMismatch;

        internal AttackLinkEvaluation(
            AttackLinkOutcome outcome)
        {
            Outcome = outcome;
        }
    }
}