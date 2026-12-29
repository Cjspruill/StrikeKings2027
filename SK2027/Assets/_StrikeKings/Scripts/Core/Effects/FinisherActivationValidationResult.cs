namespace StrikeKings.Core
{
    public enum FinisherActivationValidationOutcome
    {
        None = 0,
        ResolutionInProgress,
        InvalidMatchContext,
        InvalidSession,
        InvalidAttackState,
        InvalidAttackEvidence,
        InvalidCardZone,
        OtherResolutionPending,
        InvalidParticipants,
        NoFinisher,
        NotQualified,
        DefenderDefeated,
        InvalidDefinition,
        EligibleForResolution
    }

    public readonly struct FinisherActivationValidationResult
    {
        public FinisherActivationValidationOutcome Outcome
        {
            get;
        }

        public AttackChainResolutionSession Session { get; }

        public AttackResult Attack { get; }

        public EffectData Definition { get; }

        public AttackContext Context =>
            Attack?.Context;

        public FinisherType Finisher =>
            Attack != null
                ? Attack.FinisherQualification.Finisher
                : FinisherType.None;

        public int? SourcePlayerId =>
            Attack?.AttackerId;

        public int? OwnerId =>
            Attack?.DefenderId;

        public int? TurnNumber =>
            Context?.TurnNumber;

        public int? RoundNumber =>
            Context?.RoundNumber;

        public bool IsEligibleForResolution =>
            Outcome ==
                FinisherActivationValidationOutcome
                    .EligibleForResolution;

        internal FinisherActivationValidationResult(
            FinisherActivationValidationOutcome outcome,
            AttackChainResolutionSession session = null,
            AttackResult attack = null,
            EffectData definition = null)
        {
            Outcome = outcome;
            Session = session;
            Attack = attack;
            Definition = definition;
        }
    }
}