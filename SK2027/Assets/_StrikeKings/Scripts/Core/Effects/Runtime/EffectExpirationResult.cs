namespace StrikeKings.Core
{
    public readonly struct EffectExpirationResult
    {
        public EffectExpirationContext Context { get; }

        public EffectInstance ExpiredSpecial { get; }

        public EffectInstance ExpiredFinisher { get; }

        public bool IsValidContext =>
            Context.IsValid;

        public int ExpiredCount =>
            (ExpiredSpecial != null ? 1 : 0) +
            (ExpiredFinisher != null ? 1 : 0);

        public bool HasExpiredEffects =>
            ExpiredCount > 0;

        internal EffectExpirationResult(
            EffectExpirationContext context,
            EffectInstance expiredSpecial = null,
            EffectInstance expiredFinisher = null)
        {
            Context = context;
            ExpiredSpecial = expiredSpecial;
            ExpiredFinisher = expiredFinisher;
        }
    }
}