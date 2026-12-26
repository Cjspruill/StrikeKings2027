namespace StrikeKings.Core
{
    public readonly struct FinisherQualificationEvaluation
    {
        public FinisherQualificationOutcome Outcome { get; }

        public FinisherType Finisher { get; }

        public bool IsQualified =>
            Outcome ==
                FinisherQualificationOutcome.StandardQualified ||

            Outcome ==
                FinisherQualificationOutcome.BurnOutQualified ||

            Outcome ==
                FinisherQualificationOutcome.CreatureQualified;

        internal FinisherQualificationEvaluation(
            FinisherQualificationOutcome outcome,
            FinisherType finisher)
        {
            Outcome = outcome;
            Finisher = finisher;
        }
    }
}