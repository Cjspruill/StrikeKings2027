namespace StrikeKings.Core
{
    public enum FinisherAttackFinalizationOutcome
    {
        None = 0,
        ResolutionInProgress,
        ValidationRejected,
        FinisherResolutionPending,
        FinisherResolutionRejected,
        AttackFinalizationRejected,
        FinalizedWithoutFinisher,
        FinalizedWithUnsuccessfulFinisher,
        Finalized
    }

    public readonly struct FinisherAttackFinalizationResult
    {
        public FinisherAttackFinalizationOutcome Outcome
        {
            get;
        }

        public FinisherActivationValidationResult Validation
        {
            get;
        }

        public FinisherEffectResolutionResult? FinisherResolution
        {
            get;
        }

        public AttackChainFinalizationResult? AttackFinalization
        {
            get;
        }

        public bool Success =>
            Outcome ==
                FinisherAttackFinalizationOutcome.Finalized ||
            Outcome ==
                FinisherAttackFinalizationOutcome
                    .FinalizedWithoutFinisher;

        public bool WasFinalized =>
            AttackFinalization.HasValue &&
            AttackFinalization.Value.Success;

        public bool WasFinisherResolved =>
            FinisherResolution.HasValue &&
            FinisherResolution.Value.Success;

        public bool CanContinue =>
            WasFinalized &&
            AttackFinalization.Value.CanContinue;

        public bool SequenceEnded =>
            WasFinalized &&
            AttackFinalization.Value.SequenceEnded;

        internal FinisherAttackFinalizationResult(
            FinisherAttackFinalizationOutcome outcome,
            FinisherActivationValidationResult validation = default,
            FinisherEffectResolutionResult? finisherResolution = null,
            AttackChainFinalizationResult? attackFinalization = null)
        {
            Outcome = outcome;
            Validation = validation;
            FinisherResolution = finisherResolution;
            AttackFinalization = attackFinalization;
        }
    }
}