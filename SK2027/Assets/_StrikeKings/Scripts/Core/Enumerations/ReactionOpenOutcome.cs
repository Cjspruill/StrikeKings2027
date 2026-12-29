namespace StrikeKings.Core
{
    public enum ReactionOpenOutcome
    {
        InvalidContext = 0,
        Opened = 1,
        NoEligibleChoices = 2,
        WindowPending = 3,
        IdentityExhausted = 4,
        OwnershipRejected = 5
    }
}