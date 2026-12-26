namespace StrikeKings.Core
{
    public enum AttackDeclarationOutcome
    {
        None = 0,
        DeclarationInProgress,
        SequenceInProgress,
        CommitmentRejected,
        SessionCreationRejected,
        Declared
    }

    public readonly struct AttackDeclarationResult
    {
        public AttackDeclarationOutcome Outcome { get; }

        public AttackSequenceCommitmentResult? Commitment { get; }

        public AttackValidationResult? Validation =>
            Commitment?.Validation;

        public AttackChainResolutionSession Session { get; }

        public bool WasCommitted =>
            Commitment.HasValue && Commitment.Value.Success;

        public bool Success =>
            Outcome == AttackDeclarationOutcome.Declared;

        public bool RequiresIntegrityRecovery =>
            Outcome ==
                AttackDeclarationOutcome.SessionCreationRejected &&
            WasCommitted;

        internal AttackDeclarationResult(
            AttackDeclarationOutcome outcome,
            AttackSequenceCommitmentResult? commitment = null,
            AttackChainResolutionSession session = null)
        {
            Outcome = outcome;
            Commitment = commitment;
            Session = session;
        }
    }
}