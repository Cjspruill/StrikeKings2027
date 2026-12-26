namespace StrikeKings.Core
{
    public enum AttackSequenceTerminationReason
    {
        None = 0,
        Completed = 1,
        InsufficientEnergy = 2,
        ExplicitInterruption = 3,
        Defeat = 4,
        AttemptRejected = 5
    }
}