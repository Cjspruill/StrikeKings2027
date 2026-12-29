using System;

namespace StrikeKings.Core
{
    public sealed class SpecialCardFinalization
    {
        public SpecialCardCommitment Commitment { get; }

        public EffectResolutionResult? EffectResolution
        {
            get;
        }

        public int PlayerId =>
            Commitment.PlayerId;

        public int CardInstanceId =>
            Commitment.CardInstanceId;

        public int TurnNumber =>
            Commitment.TurnNumber;

        public int RoundNumber =>
            Commitment.RoundNumber;

        public SpecialType Special =>
            Commitment.Special;

        public FightOrFlightChoice Choice =>
            Commitment.Choice;

        public bool ReleasedMatchResolution { get; }

        public bool PreservedAttackResolution =>
            !ReleasedMatchResolution &&
            Commitment.Session != null;

        public bool WasEffectResolved =>
            EffectResolution.HasValue &&
            EffectResolution.Value.Success;

        public bool HasCommittedActivation =>
            EffectResolution.HasValue &&
            EffectResolution.Value.HasCommittedActivation;

        public bool RequiresDeckExhaustionVictory =>
            EffectResolution.HasValue &&
            EffectResolution.Value
                .RequiresDeckExhaustionVictory;

        internal SpecialCardFinalization(
            SpecialCardCommitment commitment)
        {
            Commitment = commitment ??
                throw new ArgumentNullException(
                    nameof(commitment));

            if (commitment.State !=
                SpecialCardCommitmentState
                    .AwaitingResolutionRelease)
            {
                throw new InvalidOperationException(
                    "Special commitment is not ready " +
                    "for finalization.");
            }

            if (commitment.Match.ZoneManager.GetZone(
                    commitment.CardInstanceId) !=
                CardZone.DiscardPile)
            {
                throw new InvalidOperationException(
                    "The committed Special must be discarded.");
            }

            EffectResolution =
                commitment.EffectResolution;

            ReleasedMatchResolution =
                commitment.OwnsMatchResolution;
        }
    }
}