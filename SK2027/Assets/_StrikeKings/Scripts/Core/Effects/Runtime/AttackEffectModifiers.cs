namespace StrikeKings.Core
{
    public readonly struct AttackEffectModifiers
    {
        public int EnergyCostModifier { get; }

        public int AccuracyThresholdModifier { get; }

        public int AccuracyRollModifier { get; }

        public int FlatDamageModifier { get; }

        public bool HalveDamage { get; }

        public bool BurnOutActive { get; }

        public bool StunnedActive { get; }

        public EffectInstance AccuracyRollBonusEffect
        {
            get;
        }

        public EffectInstance DamageBonusEffect
        {
            get;
        }

        public EffectInstance StaggerEffect
        {
            get;
        }

        internal AttackEffectModifiers(
            int energyCostModifier,
            int accuracyThresholdModifier,
            int accuracyRollModifier,
            int flatDamageModifier,
            bool halveDamage,
            bool burnOutActive,
            bool stunnedActive,
            EffectInstance accuracyRollBonusEffect = null,
            EffectInstance damageBonusEffect = null,
            EffectInstance staggerEffect = null)
        {
            EnergyCostModifier = energyCostModifier;

            AccuracyThresholdModifier =
                accuracyThresholdModifier;

            AccuracyRollModifier =
                accuracyRollModifier;

            FlatDamageModifier = flatDamageModifier;

            HalveDamage = halveDamage;

            BurnOutActive = burnOutActive;

            StunnedActive = stunnedActive;

            AccuracyRollBonusEffect =
                accuracyRollBonusEffect;

            DamageBonusEffect = damageBonusEffect;

            StaggerEffect = staggerEffect;
        }
    }
}