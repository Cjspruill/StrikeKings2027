using System;

namespace StrikeKings.Core
{
    public sealed partial class SpecialCardResolver
    {
        private bool isCommittingSpecial;

        internal event Action<SpecialCardCommitment>
            OnAdditionalSpecialAllowanceCommitted;

        public bool IsCommittingSpecial =>
            isCommittingSpecial;

        public SpecialCardCommitment ActiveCommitment
        {
            get;
            private set;
        }

        public bool HasActiveCommitment =>
            ActiveCommitment != null &&
            !ActiveCommitment.IsFinalized;

        internal SpecialCardCommitmentResult
            TryCommitOpenPhaseSpecial(
                int playerId,
                int cardInstanceId,
                int expectedTurnNumber,
                int expectedRoundNumber,
                SpecialActivationTiming timing,
                FightOrFlightChoice choice =
                    FightOrFlightChoice.None)
        {
            return TryCommitSpecial(
                () => ValidateOpenPhaseActivationForCommitment(
                    playerId,
                    cardInstanceId,
                    expectedTurnNumber,
                    expectedRoundNumber,
                    timing,
                    choice),
                ownsMatchResolution: true);
        }

        internal SpecialCardCommitmentResult
            TryCommitLiveAttackSpecial(
                int playerId,
                int cardInstanceId,
                int expectedTurnNumber,
                int expectedRoundNumber,
                SpecialActivationTiming timing,
                AttackChainResolutionSession session,
                int expectedAttemptIndex,
                AttackAttemptExecution execution = null,
                AttackResult attack = null,
                FightOrFlightChoice choice =
                    FightOrFlightChoice.None)
        {
            return TryCommitSpecial(
                () => ValidateLiveAttackActivationForCommitment(
                    playerId,
                    cardInstanceId,
                    expectedTurnNumber,
                    expectedRoundNumber,
                    timing,
                    session,
                    expectedAttemptIndex,
                    execution,
                    attack,
                    choice),
                ownsMatchResolution: false,
                session,
                execution,
                attack);
        }

        private SpecialCardCommitmentResult TryCommitSpecial(
            Func<SpecialActivationValidationResult> validate,
            bool ownsMatchResolution,
            AttackChainResolutionSession session = null,
            AttackAttemptExecution execution = null,
            AttackResult attack = null)
        {
            if (!Match.TryAuthorizeSpecialReactionOperation(
                    this, SpecialReactionAuthorityOperation.Commit))
            {
                return new SpecialCardCommitmentResult(
                    SpecialCardCommitmentOutcome
                        .ReactionAuthorityRequired);
            }

            if (isCommittingSpecial ||
                HasActiveCommitment)
            {
                return new SpecialCardCommitmentResult(
                    SpecialCardCommitmentOutcome
                        .CommitmentInProgress);
            }

            isCommittingSpecial = true;

            bool resolutionAcquired = false;
            bool committed = false;

            try
            {
                SpecialActivationValidationResult validation =
                    validate();

                SpecialCardCommitmentResult Finish(
                    SpecialCardCommitmentOutcome outcome,
                    SpecialCardCommitment commitment = null)
                {
                    return new SpecialCardCommitmentResult(
                        outcome,
                        validation,
                        commitment);
                }

                if (!validation.IsEligibleForCommitment)
                {
                    return Finish(
                        SpecialCardCommitmentOutcome
                            .ValidationRejected);
                }

                if (HasUnexpectedUnresolvedCards(
                        ownsMatchResolution,
                        session,
                        execution))
                {
                    return Finish(
                        SpecialCardCommitmentOutcome
                            .OtherResolutionPending);
                }

                var requests = new[]
                {
                    new CardTransferRequest(
                        validation.CardInstanceId,
                        CardZone.Hand,
                        CardZone.Resolving)
                };

                if (!Match.ZoneManager.CanTransferCards(
                    requests))
                {
                    return Finish(
                        SpecialCardCommitmentOutcome
                            .TransferRejected);
                }

                if (!Allowances.CanCommit(
                        validation.PlayerId,
                        validation.TurnNumber,
                        validation.RoundNumber))
                {
                    return Finish(
                        SpecialCardCommitmentOutcome
                            .AllowanceRejected);
                }

                var commitment =
                    new SpecialCardCommitment(
                        Match,
                        validation,
                        ownsMatchResolution,
                        session,
                        execution,
                        attack);

                if (ownsMatchResolution)
                {
                    if (!Match.TryBeginResolution())
                    {
                        return Finish(
                            SpecialCardCommitmentOutcome
                                .ResolutionRejected);
                    }

                    resolutionAcquired = true;
                }
                else if (!effects.IsCurrentSpecialTimingSession(
                    session))
                {
                    return Finish(
                        SpecialCardCommitmentOutcome
                            .ResolutionRejected);
                }

                bool transferred =
                    Match.ZoneManager.TryTransferCards(
                        requests,
                        () =>
                        {
                            if (!Allowances.TryRecordCommittedUse(
                                    validation.PlayerId,
                                    validation.TurnNumber,
                                    validation.RoundNumber))
                            {
                                throw new InvalidOperationException(
                                    "Unable to record the validated " +
                                    "Special allowance transaction.");
                            }

                            ActiveCommitment = commitment;

                            committed = true;
                        },
                        GameplayEventType.CardPlayed);

                if (!transferred)
                {
                    if (resolutionAcquired)
                    {
                        if (!Match.TryEndResolution())
                        {
                            return Finish(
                                SpecialCardCommitmentOutcome
                                    .ResolutionReleaseRejected);
                        }

                        resolutionAcquired = false;
                    }

                    return Finish(
                        SpecialCardCommitmentOutcome
                            .TransferRejected);
                }

                // Greg's ordinary first Special does not use the bonus.
                // A committed second Special consumes the extra allowance
                // even if its effect later fails.
                if (Allowances.TryGetAllowance(validation.PlayerId,
                        out int allowance, out int committedUses) &&
                    allowance > 1 && committedUses > 1 &&
                    Match.GetPlayer(validation.PlayerId).Fighter.AbilityType ==
                        FighterAbilityType.AdditionalSpecialAllowance)
                    OnAdditionalSpecialAllowanceCommitted?.Invoke(commitment);

                return Finish(
                    SpecialCardCommitmentOutcome.Committed,
                    commitment);
            }
            finally
            {
                if (resolutionAcquired &&
                    !committed)
                {
                    Match.TryEndResolution();
                }

                isCommittingSpecial = false;
            }
        }

        private bool HasUnexpectedUnresolvedCards(
            bool ownsMatchResolution,
            AttackChainResolutionSession session,
            AttackAttemptExecution execution)
        {
            int resolvingCount =
                Match.PlayerOne.GetZoneCount(
                    CardZone.Resolving) +
                Match.PlayerTwo.GetZoneCount(
                    CardZone.Resolving);

            int committedCount =
                Match.PlayerOne.GetZoneCount(
                    CardZone.CommittedAttack) +
                Match.PlayerTwo.GetZoneCount(
                    CardZone.CommittedAttack);

            if (ownsMatchResolution)
            {
                return resolvingCount != 0 ||
                       committedCount != 0;
            }

            if (session == null)
            {
                return true;
            }

            int expectedResolving =
                execution == null ? 0 : 1;

            int expectedCommitted =
                session.Chain.RemainingAttemptCount -
                expectedResolving;

            return resolvingCount != expectedResolving ||
                   committedCount != expectedCommitted;
        }

        internal bool OwnsCurrentCommitment(
            SpecialCardCommitment commitment)
        {
            return commitment != null &&
                   ReferenceEquals(
                       ActiveCommitment,
                       commitment) &&
                   ReferenceEquals(
                       commitment.Match,
                       Match) &&
                   !commitment.IsFinalized &&
                   Match.IsActive &&
                   Match.IsResolving &&
                   commitment.TurnNumber ==
                       Match.TurnNumber &&
                   commitment.RoundNumber ==
                       Match.RoundNumber;
        }
    }
}
