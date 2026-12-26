namespace StrikeKings.Core
{
    public sealed class AccuracyRollEvaluation
    {
        public AccuracyThresholdEvaluation Threshold
        {
            get;
        }

        public DiceRollResult Roll { get; }

        public int RequestedRollModifier { get; }

        public AccuracyRollOutcome Outcome { get; }

        public int? RawRoll =>
            Roll?.FirstDie;

        public bool WasRolled =>
            Roll != null;

        public int AppliedRollModifier =>
            WasRolled
                ? RequestedRollModifier
                : 0;

        public long? ModifiedRoll =>
            WasRolled
                ? (long)Roll.FirstDie +
                    AppliedRollModifier
                : (long?)null;

        public bool WasBypassed =>
            Outcome == AccuracyRollOutcome.Bypassed;

        public bool IsSuccessful =>
            Outcome == AccuracyRollOutcome.Bypassed ||
            Outcome == AccuracyRollOutcome.Succeeded;

        internal AccuracyRollEvaluation(
            AccuracyThresholdEvaluation threshold,
            DiceRollResult roll,
            int requestedRollModifier,
            AccuracyRollOutcome outcome)
        {
            Threshold = threshold;
            Roll = roll;

            RequestedRollModifier =
                requestedRollModifier;

            Outcome = outcome;
        }
    }
}