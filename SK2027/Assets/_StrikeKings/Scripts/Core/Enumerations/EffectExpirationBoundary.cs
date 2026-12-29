namespace StrikeKings.Core
{
    public enum EffectExpirationBoundary
    {
        None = 0,
        AttackEnd = 1,
        ChainEnd = 2,
        AttackPhaseEnd = 3,
        TurnEnd = 4,
        RoundEnd = 5,
        MatchEnd = 6
    }
}