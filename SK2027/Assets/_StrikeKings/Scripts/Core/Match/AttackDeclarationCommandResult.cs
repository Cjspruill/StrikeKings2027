namespace StrikeKings.Core
{
    public sealed class AttackDeclarationCommandResult
    {
        public int AttackerId { get; }

        public int DefenderId { get; }

        public MatchCommandOutcome Outcome { get; }

        public MatchPhase PhaseBefore { get; }

        public MatchPhase PhaseAfter { get; }

        public int TurnNumber { get; }

        public AttackDeclarationResult? Declaration { get; }

        public AttackValidationResult? Validation =>
            Declaration?.Validation;

        public AttackChainResolutionSession Session =>
            Declaration?.Session;

        public bool WasCommitted =>
            Declaration.HasValue &&
            Declaration.Value.WasCommitted;

        public bool RequiresIntegrityRecovery =>
            Declaration.HasValue &&
            Declaration.Value.RequiresIntegrityRecovery;

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed;

        internal AttackDeclarationCommandResult(
            int attackerId,
            int defenderId,
            MatchCommandOutcome outcome,
            MatchPhase phaseBefore,
            MatchPhase phaseAfter,
            int turnNumber,
            AttackDeclarationResult? declaration = null)
        {
            AttackerId = attackerId;
            DefenderId = defenderId;
            Outcome = outcome;

            PhaseBefore = phaseBefore;
            PhaseAfter = phaseAfter;
            TurnNumber = turnNumber;

            Declaration = declaration;
        }
    }
}