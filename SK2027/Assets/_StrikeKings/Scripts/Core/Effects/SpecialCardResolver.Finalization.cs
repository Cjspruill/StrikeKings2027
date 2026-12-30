namespace StrikeKings.Core
{
    public sealed partial class SpecialCardResolver
    {
        private bool isFinalizingSpecial;

        public bool IsFinalizingSpecial =>
            isFinalizingSpecial;

        internal SpecialCardFinalizationResult
            TryFinalizeCommittedSpecial(
                SpecialCardCommitment commitment)
        {
            if (!Match.TryAuthorizeSpecialReactionOperation(
                    this, SpecialReactionAuthorityOperation.Finalize))
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .ReactionAuthorityRequired);
            }

            if (isCommittingSpecial ||
                isExecutingSpecial ||
                isFinalizingSpecial ||
                effects.IsResolvingResourceEffect ||
                effects.IsResolvingCardEffect ||
                Match.ZoneManager.IsPublishingChanges ||
                Match.PlayerOne.ResourceResolver
                    .IsResolvingTransaction ||
                Match.PlayerTwo.ResourceResolver
                    .IsResolvingTransaction)
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .FinalizationInProgress);
            }

            if (commitment == null ||
                !OwnsCurrentCommitment(commitment))
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .InvalidCommitment);
            }

            isFinalizingSpecial = true;

            try
            {
                return FinalizeSpecialCore(commitment);
            }
            finally
            {
                isFinalizingSpecial = false;
            }
        }

        private SpecialCardFinalizationResult
            FinalizeSpecialCore(
                SpecialCardCommitment commitment)
        {
            if (commitment.State ==
                SpecialCardCommitmentState
                    .AwaitingResolutionRelease)
            {
                return ReleaseFinalizedSpecialResolution(
                    commitment);
            }

            SpecialCardCommitmentState previousState =
                commitment.State;

            bool successful =
                previousState ==
                    SpecialCardCommitmentState
                        .AwaitingFinalization;

            bool failed =
                previousState ==
                    SpecialCardCommitmentState.Failed;

            bool unexecutable =
                previousState ==
                    SpecialCardCommitmentState.Committed &&
                commitment.OwnsMatchResolution &&
                !HasValidCommittedSpecialContext(
                    commitment);

            if (!successful &&
                !failed &&
                !unexecutable)
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .InvalidState);
            }

            if (!HasRegisteredSpecialFinalizationCard(
                commitment,
                CardZone.Resolving))
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .InvalidCardZone);
            }

            if (!HasSpecialFinalizationScope(commitment))
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .InvalidResolutionContext);
            }

            if (!HasExpectedSpecialFinalizationCards(
                commitment,
                specialStillResolving: true))
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .OtherResolutionPending);
            }

            if (!commitment.TryClaimFinalization(
                unexecutable))
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .InvalidState);
            }

            bool transferred;

            try
            {
                transferred =
                    Match.ZoneManager.TryTransferCards(
                        new[]
                        {
                            new CardTransferRequest(
                                commitment.CardInstanceId,
                                CardZone.Resolving,
                                CardZone.DiscardPile)
                        },
                        commitment.MarkDiscardCompleted,
                        GameplayEventType.CardDiscarded);
            }
            catch
            {
                RecoverSpecialFinalizationState(
                    commitment,
                    previousState);

                throw;
            }

            if (!transferred)
            {
                commitment.RestoreFinalizationState(
                    previousState);

                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .TransferRejected);
            }

            return ReleaseFinalizedSpecialResolution(
                commitment);
        }

        private void RecoverSpecialFinalizationState(
            SpecialCardCommitment commitment,
            SpecialCardCommitmentState previousState)
        {
            if (commitment.State !=
                SpecialCardCommitmentState.Finalizing)
            {
                return;
            }

            if (!Match.ZoneManager.TryGetZone(
                commitment.CardInstanceId,
                out CardZone zone))
            {
                return;
            }

            if (zone == CardZone.DiscardPile)
            {
                commitment.MarkDiscardCompleted();
            }
            else if (zone == CardZone.Resolving)
            {
                commitment.RestoreFinalizationState(
                    previousState);
            }
        }

        private SpecialCardFinalizationResult
            ReleaseFinalizedSpecialResolution(
                SpecialCardCommitment commitment)
        {
            if (!OwnsCurrentCommitment(commitment))
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .InvalidCommitment);
            }

            if (commitment.State !=
                SpecialCardCommitmentState
                    .AwaitingResolutionRelease)
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .InvalidState);
            }

            if (!HasRegisteredSpecialFinalizationCard(
                commitment,
                CardZone.DiscardPile))
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .InvalidCardZone);
            }

            if (!HasSpecialFinalizationScope(commitment))
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .InvalidResolutionContext);
            }

            if (!HasExpectedSpecialFinalizationCards(
                commitment,
                specialStillResolving: false))
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .OtherResolutionPending);
            }

            var finalization =
                new SpecialCardFinalization(commitment);

            if (commitment.OwnsMatchResolution &&
                !Match.TryEndResolution())
            {
                return RejectSpecialFinalization(
                    SpecialCardFinalizationOutcome
                        .ResolutionReleaseRejected);
            }

            commitment.RecordFinalization(finalization);

            if (finalization.WasEffectResolved)
            {
                Match.ZoneManager.ReportGameplayCard(
                    GameplayEventType.CardResolved, commitment.Card);
            }

            return new SpecialCardFinalizationResult(
                finalization.WasEffectResolved
                    ? SpecialCardFinalizationOutcome
                        .Finalized
                    : SpecialCardFinalizationOutcome
                        .FinalizedWithoutSuccessfulEffect,
                finalization);
        }

        private bool HasRegisteredSpecialFinalizationCard(
            SpecialCardCommitment commitment,
            CardZone expectedZone)
        {
            CardInstance card = commitment.Card;

            if (card == null ||
                card.OwnerId != commitment.PlayerId ||
                card.CardType != CardType.Special)
            {
                return false;
            }

            return Match.ZoneManager.TryGetZone(
                       card.InstanceId,
                       out CardZone zone) &&
                   zone == expectedZone &&
                   ReferenceEquals(
                       Match.ZoneManager.GetCard(
                           card.InstanceId),
                       card);
        }

        private bool HasSpecialFinalizationScope(
            SpecialCardCommitment commitment)
        {
            if (!Match.IsActive ||
                !Match.IsResolving ||
                Match.TurnNumber != commitment.TurnNumber ||
                Match.RoundNumber != commitment.RoundNumber)
            {
                return false;
            }

            if (commitment.OwnsMatchResolution)
            {
                return commitment.Session == null &&
                       commitment.Execution == null &&
                       commitment.Attack == null;
            }

            return HasValidLiveSpecialExecutionContext(
                commitment);
        }

        private bool HasExpectedSpecialFinalizationCards(
            SpecialCardCommitment commitment,
            bool specialStillResolving)
        {
            int expectedCount =
                specialStillResolving ? 1 : 0;

            if (!commitment.OwnsMatchResolution)
            {
                AttackChain chain =
                    commitment.Session.Chain;

                int firstPendingIndex =
                    chain.ResolvedAttemptCount;

                for (int i = firstPendingIndex;
                    i < chain.Sequence.Count;
                    i++)
                {
                    int instanceId =
                        chain.Sequence.Selections[i]
                            .CardInstanceId;

                    CardZone expectedZone =
                        i == firstPendingIndex &&
                        commitment.Execution != null
                            ? CardZone.Resolving
                            : CardZone.CommittedAttack;

                    if (!Match.ZoneManager.TryGetZone(
                            instanceId,
                            out CardZone actualZone) ||
                        actualZone != expectedZone)
                    {
                        return false;
                    }

                    CardInstance attackCard =
                        Match.ZoneManager.GetCard(
                            instanceId);

                    if (attackCard.OwnerId !=
                            chain.AttackerId ||
                        attackCard.CardType !=
                            CardType.Attack)
                    {
                        return false;
                    }

                    expectedCount++;
                }
            }

            int unresolvedCount =
                CountFinalizationUnresolvedCards(
                    Match.PlayerOne) +
                CountFinalizationUnresolvedCards(
                    Match.PlayerTwo);

            return unresolvedCount == expectedCount;
        }

        private static int CountFinalizationUnresolvedCards(
            PlayerState player)
        {
            return player.GetZoneCount(
                       CardZone.Resolving) +
                   player.GetZoneCount(
                       CardZone.CommittedAttack);
        }

        private static SpecialCardFinalizationResult
            RejectSpecialFinalization(
                SpecialCardFinalizationOutcome outcome)
        {
            return new SpecialCardFinalizationResult(
                outcome);
        }
    }
}
