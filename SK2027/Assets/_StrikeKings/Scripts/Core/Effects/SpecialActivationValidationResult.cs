namespace StrikeKings.Core
{
    public enum SpecialActivationTiming
    {
        None = 0,
        OwnTurnOpenPhase = 1,
        OpponentBeforeCommitment = 2,
        BeforeOwnAttackAttempt = 3,
        IncomingAttackBeforeDamage = 4,
        AfterIncomingAttackDamage = 5
    }

    public enum SpecialActivationValidationOutcome
    {
        None = 0,
        EligibleForTimingValidation,
        MatchInactive,
        StaleContext,
        UnknownPlayer,
        ParticipantUnavailable,
        UnknownCard,
        WrongCardOwner,
        InvalidCardType,
        CardNotInHand,
        UnsupportedSpecial,
        InvalidChoice,
        UnsupportedEnergyCost,
        AllowanceExhausted,
        InvalidActivationContext,
        InvalidActivationTiming,
        SpecialsPrevented,
        EligibleForPrerequisiteValidation,
        OperationInProgress,
        EnergyCardRequired,
        EnergyCapacityFull,
        EnergyPlacementPrevented,
        EnergyPlacementAllowanceExhausted,
        NoDiscardedEnergy,
        CardOperationUnavailable,
        DurabilityAtMaximum,
        EligibleForCommitment
    }

    public readonly struct SpecialActivationValidationResult
    {
        public SpecialActivationValidationOutcome Outcome
        {
            get;
        }

        public int PlayerId { get; }

        public int CardInstanceId { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public CardInstance Card { get; }

        public SpecialCardData Definition =>
            Card?.Definition as SpecialCardData;

        public FightOrFlightChoice Choice { get; }

        public int? RemainingAllowance { get; }

        public SpecialActivationTiming Timing { get; }

        public int? SequenceId { get; }

        public int? AttemptIndex { get; }

        public bool IsEligibleForTimingValidation =>
            Outcome ==
                SpecialActivationValidationOutcome
                    .EligibleForTimingValidation;

        public bool IsEligibleForPrerequisiteValidation =>
            Outcome ==
                SpecialActivationValidationOutcome
                    .EligibleForPrerequisiteValidation;

        public bool IsEligibleForCommitment =>
            Outcome ==
                SpecialActivationValidationOutcome
                    .EligibleForCommitment;

        internal SpecialActivationValidationResult(
            SpecialActivationValidationOutcome outcome,
            int playerId,
            int cardInstanceId,
            int turnNumber,
            int roundNumber,
            FightOrFlightChoice choice,
            CardInstance card = null,
            int? remainingAllowance = null,
            SpecialActivationTiming timing =
                SpecialActivationTiming.None,
            int? sequenceId = null,
            int? attemptIndex = null)
        {
            Outcome = outcome;

            PlayerId = playerId;
            CardInstanceId = cardInstanceId;

            TurnNumber = turnNumber;
            RoundNumber = roundNumber;

            Choice = choice;
            Card = card;

            RemainingAllowance = remainingAllowance;

            Timing = timing;

            SequenceId = sequenceId;
            AttemptIndex = attemptIndex;
        }
    }
}