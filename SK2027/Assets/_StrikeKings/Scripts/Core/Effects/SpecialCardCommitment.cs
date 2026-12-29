using System;

namespace StrikeKings.Core
{
    public enum SpecialCardCommitmentState
    {
        None = 0,
        Committed,
        Resolving,
        AwaitingFinalization,
        Failed,
        Finalizing,
        AwaitingResolutionRelease,
        Finalized
    }

    public sealed partial class SpecialCardCommitment
    {
        internal MatchState Match { get; }

        public SpecialActivationValidationResult Validation
        {
            get;
        }

        public int PlayerId =>
            Validation.PlayerId;

        public int TurnNumber =>
            Validation.TurnNumber;

        public int RoundNumber =>
            Validation.RoundNumber;

        public CardInstance Card =>
            Validation.Card;

        public int CardInstanceId =>
            Card.InstanceId;

        public SpecialType Special { get; }

        public FightOrFlightChoice Choice =>
            Validation.Choice;

        public SpecialActivationTiming Timing =>
            Validation.Timing;

        public bool OwnsMatchResolution { get; }

        internal AttackChainResolutionSession Session { get; }

        internal AttackAttemptExecution Execution { get; }

        internal AttackResult Attack { get; }

        public SpecialCardCommitmentState State
        {
            get;
            private set;
        } = SpecialCardCommitmentState.Committed;

        public bool IsFinalized =>
            State == SpecialCardCommitmentState.Finalized;

        internal SpecialCardCommitment(
            MatchState match,
            SpecialActivationValidationResult validation,
            bool ownsMatchResolution,
            AttackChainResolutionSession session = null,
            AttackAttemptExecution execution = null,
            AttackResult attack = null)
        {
            Match = match ??
                throw new ArgumentNullException(
                    nameof(match));

            if (!validation.IsEligibleForCommitment ||
                validation.Card == null ||
                validation.Definition == null)
            {
                throw new ArgumentException(
                    "An eligible Special commitment is required.",
                    nameof(validation));
            }

            if (ownsMatchResolution == (session != null))
            {
                throw new ArgumentException(
                    "Invalid Special resolution ownership.",
                    nameof(ownsMatchResolution));
            }

            Validation = validation;

            Special = validation.Definition.SpecialType;

            OwnsMatchResolution = ownsMatchResolution;

            Session = session;
            Execution = execution;
            Attack = attack;
        }
    }
}