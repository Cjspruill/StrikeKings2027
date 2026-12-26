namespace StrikeKings.Core
{
    public readonly struct AttackDefensiveDamageEvaluation
    {
        public AttackDamageMagnitudeEvaluation Magnitude { get; }

        public AttackContactType ContactType { get; }

        public AttackDamageReductionType ReductionType { get; }

        public int DefensiveReduction { get; }

        public long AppliedDefensiveReduction { get; }

        public long FinalDamage { get; }

        public long DamageBeforeDefense =>
            Magnitude.DamageBeforeDefense;

        public bool IsContact =>
            ContactType == AttackContactType.Contact ||
            ContactType == AttackContactType.Blocked;

        public bool IsBlocked =>
            ContactType == AttackContactType.Blocked;

        internal AttackDefensiveDamageEvaluation(
            AttackDamageMagnitudeEvaluation magnitude,
            AttackContactType contactType,
            AttackDamageReductionType reductionType,
            int defensiveReduction,
            long appliedDefensiveReduction,
            long finalDamage)
        {
            Magnitude = magnitude;
            ContactType = contactType;
            ReductionType = reductionType;
            DefensiveReduction = defensiveReduction;
            AppliedDefensiveReduction = appliedDefensiveReduction;
            FinalDamage = finalDamage;
        }
    }
}