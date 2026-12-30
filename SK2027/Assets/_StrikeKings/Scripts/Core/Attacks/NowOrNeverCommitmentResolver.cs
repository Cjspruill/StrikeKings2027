using System;

namespace StrikeKings.Core
{
    public sealed class NowOrNeverCommitmentResolver
    {
        private readonly NowOrNeverValidator validator;

        // Notify only after atomic card transfer and attack commitment.
        internal event Action<NowOrNeverCommitment> OnGameplayAttemptCommitted;

        public MatchState Match => validator.Match;

        public NowOrNeverCommitment ActiveCommitment
        {
            get;
            private set;
        }

        public bool HasActiveCommitment =>
            OwnsCurrentCommitment(ActiveCommitment);

        internal NowOrNeverCommitmentResolver(
            NowOrNeverValidator validator)
        {
            this.validator = validator
                ?? throw new ArgumentNullException(nameof(validator));
        }

        internal bool OwnsCurrentCommitment(
            NowOrNeverCommitment commitment)
        {
            return commitment != null &&
                   ReferenceEquals(ActiveCommitment, commitment) &&
                   ReferenceEquals(commitment.Match, Match) &&
                   Match.IsActive &&
                   Match.IsResolving &&
                   Match.HasCommittedNowOrNeverThisTurn &&
                   Match.CurrentPhase == MatchPhase.Attack &&
                   commitment.PlayerId == Match.ActivePlayerId &&
                   commitment.TurnNumber == Match.TurnNumber &&
                   commitment.RoundNumber == Match.RoundNumber;
        }

        internal NowOrNeverCommitmentResult TryCommit(
            int playerId,
            int cardInstanceId)
        {
            NowOrNeverValidationResult validation =
                validator.ValidateDeclaration(
                    playerId,
                    cardInstanceId);

            if (!validation.IsValid)
            {
                return new NowOrNeverCommitmentResult(
                    NowOrNeverCommitmentOutcome.ValidationRejected,
                    validation);
            }

            var commitment = new NowOrNeverCommitment(
                Match,
                validation);

            if (!Match.TryBeginResolution())
            {
                return new NowOrNeverCommitmentResult(
                    NowOrNeverCommitmentOutcome.ResolutionRejected,
                    validation);
            }

            if (!Match.CanRecordAttackCommitment(playerId))
            {
                return RejectAndReleaseResolution(
                    NowOrNeverCommitmentOutcome.CommitmentRejected,
                    validation);
            }

            bool transferred = Match.ZoneManager.TryTransferCards(
                new[]
                {
                    new CardTransferRequest(
                        cardInstanceId,
                        CardZone.Hand,
                        CardZone.CommittedAttack)
                },
                () =>
                {
                    Match.RecordAttackCommitment(
                        playerId,
                        AttackCommitmentKind.NowOrNever);

                    ActiveCommitment = commitment;
                },
                GameplayEventType.CardPlayed);

            if (!transferred)
            {
                return RejectAndReleaseResolution(
                    NowOrNeverCommitmentOutcome.TransferRejected,
                    validation);
            }

            OnGameplayAttemptCommitted?.Invoke(commitment);

            return new NowOrNeverCommitmentResult(
                NowOrNeverCommitmentOutcome.Committed,
                validation,
                commitment);
        }

        private NowOrNeverCommitmentResult RejectAndReleaseResolution(
            NowOrNeverCommitmentOutcome outcome,
            NowOrNeverValidationResult validation)
        {
            if (!Match.TryEndResolution())
            {
                return new NowOrNeverCommitmentResult(
                    NowOrNeverCommitmentOutcome.ResolutionReleaseRejected,
                    validation);
            }

            return new NowOrNeverCommitmentResult(
                outcome,
                validation);
        }
    }
}
