namespace StrikeKings.Core
{
    public enum FinisherEffectResolutionOutcome
    {
        None = 0,
        ResolutionInProgress,
        ValidationRejected,
        AlreadyClaimed,
        ClaimRejected,
        EffectRejected,
        EffectInterrupted,
        ExecutionFailed,
        Resolved
    }

    public readonly struct FinisherEffectResolutionResult
    {
        public FinisherEffectResolutionOutcome Outcome
        {
            get;
        }

        public FinisherActivationValidationResult Validation
        {
            get;
        }

        public EffectResolutionResult? EffectResolution
        {
            get;
        }

        public AttackResult Attack =>
            Validation.Attack;

        public FinisherType Finisher =>
            Validation.Finisher;

        public bool Success =>
            Outcome ==
                FinisherEffectResolutionOutcome.Resolved;

        public bool WasClaimed =>
            Outcome ==
                FinisherEffectResolutionOutcome.EffectRejected ||
            Outcome ==
                FinisherEffectResolutionOutcome.EffectInterrupted ||
            Outcome ==
                FinisherEffectResolutionOutcome.ExecutionFailed ||
            Outcome ==
                FinisherEffectResolutionOutcome.Resolved;

        public bool HasCommittedActivation =>
            EffectResolution.HasValue &&
            EffectResolution.Value.HasCommittedActivation;

        internal FinisherEffectResolutionResult(
            FinisherEffectResolutionOutcome outcome,
            FinisherActivationValidationResult validation = default,
            EffectResolutionResult? effectResolution = null)
        {
            Outcome = outcome;
            Validation = validation;
            EffectResolution = effectResolution;
        }
    }
}