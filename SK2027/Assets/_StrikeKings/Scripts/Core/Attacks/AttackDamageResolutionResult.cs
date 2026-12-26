namespace StrikeKings.Core
{
    public readonly struct AttackDamageResolutionResult
    {
        public int DefenderId { get; }

        public AttackDefensiveDamageEvaluation Evaluation { get; }

        public AttackDamageResolutionOutcome Outcome { get; }

        public int SubmittedDamage { get; }

        public int DurabilityBefore { get; }

        public int DurabilityAfter { get; }

        public ResourceTransactionResult? Transaction { get; }

        public bool Success =>
            Outcome == AttackDamageResolutionOutcome.NoContact ||
            Outcome == AttackDamageResolutionOutcome.NoDamage ||
            Outcome == AttackDamageResolutionOutcome.DamageApplied;

        public bool WasDamageCommitted =>
            Transaction.HasValue &&
            Transaction.Value.Success;

        public int DurabilityLost =>
            Transaction?.DurabilityLost ?? 0;

        public bool DefeatPrevented =>
            Transaction?.DefeatPrevented ?? false;

        public bool DefeatFinalized =>
            WasDamageCommitted &&
            Transaction.Value.IsDefeated;

        internal AttackDamageResolutionResult(
            int defenderId,
            AttackDefensiveDamageEvaluation evaluation,
            AttackDamageResolutionOutcome outcome,
            int submittedDamage,
            int durabilityBefore,
            int durabilityAfter,
            ResourceTransactionResult? transaction = null)
        {
            DefenderId = defenderId;
            Evaluation = evaluation;
            Outcome = outcome;
            SubmittedDamage = submittedDamage;
            DurabilityBefore = durabilityBefore;
            DurabilityAfter = durabilityAfter;
            Transaction = transaction;
        }
    }
}