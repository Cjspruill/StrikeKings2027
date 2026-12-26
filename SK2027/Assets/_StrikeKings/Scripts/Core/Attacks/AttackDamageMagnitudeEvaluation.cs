namespace StrikeKings.Core
{
    public readonly struct AttackDamageMagnitudeEvaluation
    {
        public int BaseDamage { get; }
        public int FlatDamageModifier { get; }

        public bool IsHalved { get; }

        public long DamageAfterFlatModifiers { get; }
        public long DamageAfterMultiplier { get; }
        public long DamageBeforeDefense { get; }

        public bool AppliedMinimumDamage =>
            DamageAfterMultiplier < DamageBeforeDefense;

        internal AttackDamageMagnitudeEvaluation(
            int baseDamage,
            int flatDamageModifier,
            bool isHalved,
            long damageAfterFlatModifiers,
            long damageAfterMultiplier,
            long damageBeforeDefense)
        {
            BaseDamage = baseDamage;
            FlatDamageModifier = flatDamageModifier;
            IsHalved = isHalved;

            DamageAfterFlatModifiers = damageAfterFlatModifiers;
            DamageAfterMultiplier = damageAfterMultiplier;
            DamageBeforeDefense = damageBeforeDefense;
        }
    }
}