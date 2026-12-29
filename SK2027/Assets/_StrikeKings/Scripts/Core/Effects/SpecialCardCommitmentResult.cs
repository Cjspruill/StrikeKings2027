namespace StrikeKings.Core
{
    public enum SpecialCardCommitmentOutcome
    {
        None = 0,
        CommitmentInProgress,
        ValidationRejected,
        OtherResolutionPending,
        AllowanceRejected,
        ResolutionRejected,
        TransferRejected,
        ResolutionReleaseRejected,
        Committed,
        ReactionAuthorityRequired
    }

    public readonly struct SpecialCardCommitmentResult
    {
        public SpecialCardCommitmentOutcome Outcome
        {
            get;
        }

        public SpecialActivationValidationResult Validation
        {
            get;
        }

        public SpecialCardCommitment Commitment
        {
            get;
        }

        public bool Success =>
            Outcome ==
                SpecialCardCommitmentOutcome.Committed;

        internal SpecialCardCommitmentResult(
            SpecialCardCommitmentOutcome outcome,
            SpecialActivationValidationResult validation =
                default,
            SpecialCardCommitment commitment = null)
        {
            Outcome = outcome;
            Validation = validation;
            Commitment = commitment;
        }
    }
}