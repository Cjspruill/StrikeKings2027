namespace StrikeKings.Core
{
    public enum NowOrNeverValidationOutcome
    {
        None = 0,
        Valid,
        MatchInactive,
        ResolutionInProgress,
        IncorrectPhase,
        UnknownPlayer,
        PlayerNotActiveTurn,
        ParticipantUnavailable,
        TurnUninitialized,
        TurnDrawNotResolved,
        AttackAlreadyCommitted,
        UnresolvedCards,
        UnknownCard,
        WrongCardOwner,
        InvalidCardType,
        CardNotInHand,
        InsufficientEnergy,

        TargetProtectedByIntimidate
    }

    public readonly struct NowOrNeverValidationResult
    {
        public const int MinimumEnergyRequired = 2;

        public NowOrNeverValidationOutcome Outcome { get; }

        public int PlayerId { get; }

        public int CardInstanceId { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public CardInstance Card { get; }

        public int? AvailableEnergy { get; }

        public bool IsValid =>
            Outcome == NowOrNeverValidationOutcome.Valid;

        internal NowOrNeverValidationResult(
            NowOrNeverValidationOutcome outcome,
            int playerId,
            int cardInstanceId,
            int turnNumber,
            int roundNumber,
            CardInstance card = null,
            int? availableEnergy = null)
        {
            Outcome = outcome;

            PlayerId = playerId;
            CardInstanceId = cardInstanceId;

            TurnNumber = turnNumber;
            RoundNumber = roundNumber;

            Card = card;
            AvailableEnergy = availableEnergy;
        }
    }
}