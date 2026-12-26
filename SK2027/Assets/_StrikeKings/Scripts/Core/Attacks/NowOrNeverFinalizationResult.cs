namespace StrikeKings.Core
{
    public readonly struct NowOrNeverFinalizationResult
    {
        public NowOrNeverFinalizationOutcome Outcome
        {
            get;
        }

        public NowOrNeverFinalization Finalization
        {
            get;
        }

        public bool Success =>
            Outcome ==
                NowOrNeverFinalizationOutcome.Finalized ||
            Outcome ==
                NowOrNeverFinalizationOutcome
                    .FinalizedWithoutExecution;

        public bool HasVictoryEvidence =>
            Finalization != null &&
            Finalization.HasVictoryEvidence;

        public bool WasAborted =>
            Finalization != null &&
            Finalization.WasAborted;

        internal NowOrNeverFinalizationResult(
            NowOrNeverFinalizationOutcome outcome,
            NowOrNeverFinalization finalization = null)
        {
            Outcome = outcome;
            Finalization = finalization;
        }
    }
}