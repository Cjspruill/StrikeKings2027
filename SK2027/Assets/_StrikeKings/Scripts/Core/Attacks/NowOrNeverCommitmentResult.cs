namespace StrikeKings.Core
{
    public enum NowOrNeverCommitmentOutcome
    {
        None = 0,
        ValidationRejected,
        ResolutionRejected,
        CommitmentRejected,
        TransferRejected,
        ResolutionReleaseRejected,
        Committed
    }

    public readonly struct NowOrNeverCommitmentResult
    {
        public NowOrNeverCommitmentOutcome Outcome { get; }

        public NowOrNeverValidationResult Validation { get; }

        public NowOrNeverCommitment Commitment { get; }

        public bool Success =>
            Outcome == NowOrNeverCommitmentOutcome.Committed;

        internal NowOrNeverCommitmentResult(
            NowOrNeverCommitmentOutcome outcome,
            NowOrNeverValidationResult validation,
            NowOrNeverCommitment commitment = null)
        {
            Outcome = outcome;
            Validation = validation;
            Commitment = commitment;
        }
    }
}