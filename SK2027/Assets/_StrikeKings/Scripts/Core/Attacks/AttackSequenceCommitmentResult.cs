namespace StrikeKings.Core
{
    public readonly struct AttackSequenceCommitmentResult
    {
        public AttackSequenceCommitmentOutcome Outcome { get; }

        public AttackValidationResult Validation { get; }

        public AttackChain Chain { get; }

        public bool Success =>
            Outcome == AttackSequenceCommitmentOutcome.Committed;

        internal AttackSequenceCommitmentResult(
            AttackSequenceCommitmentOutcome outcome,
            AttackValidationResult validation,
            AttackChain chain = null)
        {
            Outcome = outcome;
            Validation = validation;
            Chain = chain;
        }
    }
}