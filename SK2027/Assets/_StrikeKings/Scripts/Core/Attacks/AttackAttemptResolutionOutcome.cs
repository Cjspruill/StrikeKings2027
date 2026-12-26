namespace StrikeKings.Core
{
    public enum AttackAttemptResolutionOutcome
    {
        None = 0,
        InvalidExecution = 1,
        StaleExecution = 2,
        CompletionAlreadyClaimed = 3,
        InvalidReaction = 4,
        FinisherEvaluationRejected = 5,
        CostRejected = 6,
        DamageRejected = 7,
        Resolved = 8
    }
}