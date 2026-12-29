namespace StrikeKings.Core
{
    public enum EffectLifetime
    {
        None = 0,
        Immediate = 1,
        CurrentAttackEnd = 2,
        CurrentTurnEnd = 3,
        CurrentAttackPhaseEnd = 4,
        NextEligibleOwnerAttackPhaseEnd = 5,
        NextAffectedTurnEnd = 6,
        NextAffectedAttackPhaseEnd = 7,
        RoundEnd = 8,
        ProtectedChainOrRoundEnd = 9
    }
}