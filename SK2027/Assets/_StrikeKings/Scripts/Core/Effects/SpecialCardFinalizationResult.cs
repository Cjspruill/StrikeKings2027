namespace StrikeKings.Core
{
    public enum SpecialCardFinalizationOutcome
    {
        None = 0,
        FinalizationInProgress,
        InvalidCommitment,
        InvalidState,
        InvalidCardZone,
        InvalidResolutionContext,
        OtherResolutionPending,
        TransferRejected,
        ResolutionReleaseRejected,
        Finalized,
        FinalizedWithoutSuccessfulEffect,
        ReactionAuthorityRequired
    }

    public readonly struct SpecialCardFinalizationResult
    {
        public SpecialCardFinalizationOutcome Outcome
        {
            get;
        }

        public SpecialCardFinalization Finalization
        {
            get;
        }

        public bool Success =>
            Outcome ==
                SpecialCardFinalizationOutcome.Finalized ||
            Outcome ==
                SpecialCardFinalizationOutcome
                    .FinalizedWithoutSuccessfulEffect;

        public bool WasEffectResolved =>
            Finalization != null &&
            Finalization.WasEffectResolved;

        public bool RequiresDeckExhaustionVictory =>
            Finalization != null &&
            Finalization.RequiresDeckExhaustionVictory;

        internal SpecialCardFinalizationResult(
            SpecialCardFinalizationOutcome outcome,
            SpecialCardFinalization finalization = null)
        {
            Outcome = outcome;
            Finalization = finalization;
        }
    }
}