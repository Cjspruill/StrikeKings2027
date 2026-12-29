namespace StrikeKings.Core
{
    public readonly struct DefenseEffectModifiers
    {
        public AttackDefenseReaction Reaction { get; }

        public EffectInstance DefenseEffect { get; }

        public EffectInstance BiteDownEffect { get; }

        public bool HasDefenseReaction =>
            Reaction != AttackDefenseReaction.None;

        public bool BiteDownAuthorized =>
            BiteDownEffect != null;

        internal DefenseEffectModifiers(
            AttackDefenseReaction reaction,
            EffectInstance defenseEffect = null,
            EffectInstance biteDownEffect = null)
        {
            Reaction = reaction;

            DefenseEffect = defenseEffect;

            BiteDownEffect = biteDownEffect;
        }
    }
}