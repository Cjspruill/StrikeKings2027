namespace StrikeKings.Core
{
    public readonly struct EffectExpirationContext
    {
        public EffectExpirationBoundary Boundary { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public int? ActivePlayerId { get; }

        public int? SequenceId { get; }

        public int? AttemptIndex { get; }

        public int? ChainId { get; }

        public EffectExpirationContext(
            EffectExpirationBoundary boundary,
            int turnNumber,
            int roundNumber,
            int? activePlayerId = null,
            int? sequenceId = null,
            int? attemptIndex = null,
            int? chainId = null)
        {
            Boundary = boundary;
            TurnNumber = turnNumber;
            RoundNumber = roundNumber;
            ActivePlayerId = activePlayerId;
            SequenceId = sequenceId;
            AttemptIndex = attemptIndex;
            ChainId = chainId;
        }

        public bool IsValid
        {
            get
            {
                if (TurnNumber <= 0 ||
                    RoundNumber <= 0)
                {
                    return false;
                }

                if (ActivePlayerId.HasValue &&
                    ActivePlayerId.Value < 0)
                {
                    return false;
                }

                if (SequenceId.HasValue &&
                    SequenceId.Value <= 0)
                {
                    return false;
                }

                if (ChainId.HasValue &&
                    ChainId.Value <= 0)
                {
                    return false;
                }

                if (AttemptIndex.HasValue &&
                    (
                        AttemptIndex.Value < 0 ||
                        AttemptIndex.Value >= 3
                    ))
                {
                    return false;
                }

                return Boundary switch
                {
                    EffectExpirationBoundary.AttackEnd =>
                        ActivePlayerId.HasValue &&
                        SequenceId.HasValue &&
                        AttemptIndex.HasValue,

                    EffectExpirationBoundary.ChainEnd =>
                        ActivePlayerId.HasValue &&
                        SequenceId.HasValue &&
                        ChainId.HasValue &&
                        !AttemptIndex.HasValue,

                    EffectExpirationBoundary.AttackPhaseEnd or
                    EffectExpirationBoundary.TurnEnd =>
                        ActivePlayerId.HasValue &&
                        !SequenceId.HasValue &&
                        !AttemptIndex.HasValue &&
                        !ChainId.HasValue,

                    EffectExpirationBoundary.RoundEnd or
                    EffectExpirationBoundary.MatchEnd =>
                        !SequenceId.HasValue &&
                        !AttemptIndex.HasValue &&
                        !ChainId.HasValue,

                    _ => false
                };
            }
        }
    }
}