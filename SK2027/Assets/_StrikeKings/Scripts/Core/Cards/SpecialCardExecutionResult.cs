namespace StrikeKings.Core
{
    public enum SpecialCardExecutionOutcome
    {
        None = 0,
        ExecutionInProgress,
        InvalidCommitment,
        InvalidState,
        InvalidDefinition,
        InvalidActivationContext,
        InvalidCardZone,
        EffectRejected,
        EffectInterrupted,
        Resolved,
        ReactionAuthorityRequired
    }

    public readonly struct SpecialCardExecutionResult
    {
        public SpecialCardExecutionOutcome Outcome { get; }

        public SpecialCardCommitment Commitment { get; }

        public EffectResolutionResult? EffectResolution { get; }

        public bool Success =>
            Outcome == SpecialCardExecutionOutcome.Resolved;

        public bool HasCommittedActivation =>
            EffectResolution.HasValue &&
            EffectResolution.Value.HasCommittedActivation;

        public bool RequiresDeckExhaustionVictory =>
            EffectResolution.HasValue &&
            EffectResolution.Value
                .RequiresDeckExhaustionVictory;

        internal SpecialCardExecutionResult(
            SpecialCardExecutionOutcome outcome,
            SpecialCardCommitment commitment = null,
            EffectResolutionResult? effectResolution = null)
        {
            Outcome = outcome;
            Commitment = commitment;
            EffectResolution = effectResolution;
        }
    }
}