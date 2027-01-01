namespace StrikeKings.Core
{
    public enum AttackValidationOutcome
    {
        None = 0,
        Valid = 1,

        MatchInactive = 2,
        ResolutionInProgress = 3,
        IncorrectPhase = 4,

        UnknownAttacker = 5,
        UnknownDefender = 6,
        SelfTarget = 7,
        AttackerNotActivePlayer = 8,

        ParticipantUnavailable = 9,
        TurnUninitialized = 10,
        UnresolvedAttackCards = 11,

        MissingSequence = 12,
        UnknownCard = 13,
        WrongCardOwner = 14,
        InvalidCardType = 15,
        CardNotInHand = 16,

        IneligibleAttackTier = 17,
        UnnecessaryTierSubstitution = 18,
        InvalidSubstitutionPosition = 19,
        TierSubstitutionUnavailable = 20,
        SubstitutionCannotCompleteChain = 21,
        InsufficientInitialEnergy = 22,

        MissingChain = 23,
        NoPendingAttempt = 24,
        ResolutionNotActive = 25,
        StaleAttackSequence = 26,
        CardNotCommitted = 27,
        InsufficientAttemptEnergy = 28,

        AttackAlreadyCommitted = 29,

        TargetProtectedByIntimidate = 30,

        DescendingAttackTier = 31,

        InsufficientSequenceEnergy = 32
    }
}
