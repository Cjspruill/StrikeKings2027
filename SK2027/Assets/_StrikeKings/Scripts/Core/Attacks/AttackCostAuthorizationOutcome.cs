namespace StrikeKings.Core
{
    public enum AttackCostAuthorizationOutcome
    {
        None = 0,
        AttackerInactive = 1,
        InsufficientEnergy = 2,
        AuthorizedBeforeAccuracy = 3,
        AuthorizedDeferred = 4
    }
}