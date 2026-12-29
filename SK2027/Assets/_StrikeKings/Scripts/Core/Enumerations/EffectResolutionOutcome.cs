namespace StrikeKings.Core
{
    public enum EffectResolutionOutcome
    {
        None = 0,
        InvalidMatch = 1,
        StaleContext = 2,
        InvalidParticipants = 3,
        InvalidDefinition = 4,
        InvalidActivationContext = 5,
        RequiresSpecializedResolution = 6,
        ActivationIdExhausted = 7,
        SlotRejected = 8,
        Resolved = 9,
        ResourceTransactionRejected = 10,
        ResolutionInProgress = 11,
        CardOperationRejected = 12,
        CardOperationInterrupted = 13,
        ReactionAuthorityRequired = 14
    }
}