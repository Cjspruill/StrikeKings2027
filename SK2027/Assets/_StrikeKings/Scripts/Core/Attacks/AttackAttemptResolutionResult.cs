namespace StrikeKings.Core
{
    public readonly struct AttackAttemptResolutionResult
    {
        public AttackAttemptResolutionOutcome Outcome { get; }

        public AttackResult Result { get; }

        public AttackContactEvaluation? Contact { get; }

        public AttackDamageResolutionResult? Damage { get; }

        public bool Success =>
            Outcome == AttackAttemptResolutionOutcome.Resolved;

        internal AttackAttemptResolutionResult(
            AttackAttemptResolutionOutcome outcome,
            AttackResult result = null,
            AttackContactEvaluation? contact = null,
            AttackDamageResolutionResult? damage = null)
        {
            Outcome = outcome;
            Result = result;
            Contact = contact;
            Damage = damage;
        }
    }
}