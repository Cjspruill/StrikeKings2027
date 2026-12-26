namespace StrikeKings.Core
{
    public readonly struct AttackContactEvaluation
    {
        public AccuracyRollEvaluation Accuracy { get; }

        public AttackDefenseReaction DefenseReaction { get; }

        public AttackContactType ContactType { get; }

        public AttackDamageReductionType DamageReductionType { get; }

        public bool IsContact =>
            ContactType == AttackContactType.Contact ||
            ContactType == AttackContactType.Blocked;

        public bool IsMiss =>
            ContactType == AttackContactType.Miss ||
            ContactType == AttackContactType.ForcedMiss;

        public bool IsForcedMiss =>
            ContactType == AttackContactType.ForcedMiss;

        public bool IsBlocked =>
            ContactType == AttackContactType.Blocked;

        internal AttackContactEvaluation(
            AccuracyRollEvaluation accuracy,
            AttackDefenseReaction defenseReaction,
            AttackContactType contactType,
            AttackDamageReductionType damageReductionType)
        {
            Accuracy = accuracy;
            DefenseReaction = defenseReaction;
            ContactType = contactType;
            DamageReductionType = damageReductionType;
        }
    }
}