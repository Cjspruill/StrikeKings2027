using System;

namespace StrikeKings.Core
{
    public sealed class NowOrNeverFinalizationResolver
    {
        private readonly NowOrNeverCommitmentResolver
            commitments;

        // Only finalized, recorded evidence is exposed to match history.
        internal event Action<NowOrNeverFinalization> OnGameplayAttemptFinalized;

        public MatchState Match =>
            commitments.Match;

        internal NowOrNeverFinalizationResolver(
            NowOrNeverCommitmentResolver commitments)
        {
            this.commitments = commitments ??
                throw new ArgumentNullException(
                    nameof(commitments));
        }

        internal NowOrNeverFinalizationResult TryFinalize(
            NowOrNeverCommitment commitment)
        {
            if (!commitments.OwnsCurrentCommitment(
                commitment))
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .InvalidCommitment);
            }

            if (commitment.State ==
                NowOrNeverExecutionState
                    .AwaitingResolutionRelease)
            {
                return ReleaseAfterDiscard(commitment);
            }

            NowOrNeverExecutionState previousState =
                commitment.State;

            bool executed =
                previousState ==
                    NowOrNeverExecutionState
                        .AwaitingFinalization;

            bool aborted =
                previousState ==
                    NowOrNeverExecutionState.Failed ||

                (previousState ==
                    NowOrNeverExecutionState.Committed &&
                    CanFinalizeUnexecutedCommitment(
                        commitment));

            if (!executed && !aborted)
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .InvalidState);
            }

            if (executed != (commitment.Execution != null))
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .InvalidState);
            }

            if (!IsRegisteredCommitmentCard(commitment))
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .InvalidCardZone);
            }

            CardZoneManager zones =
                Match.ZoneManager;

            CardZone zone =
                zones.GetZone(
                    commitment.CardInstanceId);

            if (executed &&
                zone != CardZone.Resolving)
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .InvalidCardZone);
            }

            if (aborted &&
                zone != CardZone.CommittedAttack &&
                zone != CardZone.Resolving)
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .InvalidCardZone);
            }

            if (CountUnresolvedCards() != 1)
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .OtherResolutionPending);
            }

            if (!commitment.TryClaimFinalization())
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .InvalidState);
            }

            bool transferred;

            try
            {
                transferred =
                    zones.TryTransferCard(
                        commitment.CardInstanceId,
                        zone,
                        CardZone.DiscardPile,
                        GameplayEventType.CardDiscarded);
            }
            catch
            {
                CardZone currentZone =
                    zones.GetZone(
                        commitment.CardInstanceId);

                if (currentZone == CardZone.DiscardPile)
                {
                    commitment.MarkDiscardCompleted();
                }
                else if (currentZone == zone)
                {
                    commitment.RestoreFinalizationState(
                        previousState);
                }

                throw;
            }

            if (!transferred)
            {
                commitment.RestoreFinalizationState(
                    previousState);

                return Reject(
                    NowOrNeverFinalizationOutcome
                        .TransferRejected);
            }

            commitment.MarkDiscardCompleted();

            return ReleaseAfterDiscard(commitment);
        }

        private NowOrNeverFinalizationResult
            ReleaseAfterDiscard(
                NowOrNeverCommitment commitment)
        {
            if (!commitments.OwnsCurrentCommitment(
                commitment))
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .InvalidCommitment);
            }

            if (commitment.State !=
                NowOrNeverExecutionState
                    .AwaitingResolutionRelease)
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .InvalidState);
            }

            if (!IsRegisteredCommitmentCard(commitment) ||
                Match.ZoneManager.GetZone(
                    commitment.CardInstanceId) !=
                    CardZone.DiscardPile)
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .InvalidCardZone);
            }

            if (CountUnresolvedCards() != 0)
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .OtherResolutionPending);
            }

            var finalization =
                new NowOrNeverFinalization(
                    commitment);

            if (!Match.TryEndResolution())
            {
                return Reject(
                    NowOrNeverFinalizationOutcome
                        .ResolutionReleaseRejected);
            }

            commitment.RecordFinalization(
                finalization);

            Match.RecordNowOrNeverFinalization(
    finalization);

            if (finalization.WasExecuted)
            {
                Match.ZoneManager.ReportGameplayCard(
                    GameplayEventType.CardResolved, commitment.Card);
            }

            OnGameplayAttemptFinalized?.Invoke(finalization);

            return new NowOrNeverFinalizationResult(
                finalization.WasExecuted
                    ? NowOrNeverFinalizationOutcome.Finalized
                    : NowOrNeverFinalizationOutcome
                        .FinalizedWithoutExecution,
                finalization);
        }

        private bool IsRegisteredCommitmentCard(
            NowOrNeverCommitment commitment)
        {
            CardZoneManager zones =
                Match.ZoneManager;

            return zones.IsRegistered(
                    commitment.CardInstanceId) &&
                ReferenceEquals(
                    zones.GetCard(
                        commitment.CardInstanceId),
                    commitment.Card) &&
                commitment.Card.OwnerId ==
                    commitment.PlayerId &&
                commitment.Card.CardType ==
                    CardType.NowOrNever;
        }

        private bool CanFinalizeUnexecutedCommitment(
            NowOrNeverCommitment commitment)
        {
            PlayerState player =
                Match.GetPlayer(
                    commitment.PlayerId);

            PlayerState opponent =
                Match.GetOpponent(
                    commitment.PlayerId);

            return !IsParticipantAvailable(player) ||
                !IsParticipantAvailable(opponent) ||
                player.Energy.AvailableEnergy < 2;
        }

        private static bool IsParticipantAvailable(
            PlayerState player)
        {
            return player != null &&
                !player.IsDisposed &&
                player.IsActive &&
                !player.Cards.IsDisposed &&
                !player.Cards.Deck.IsDisposed;
        }

        private int CountUnresolvedCards()
        {
            return CountUnresolvedCards(Match.PlayerOne) +
                CountUnresolvedCards(Match.PlayerTwo);
        }

        private static int CountUnresolvedCards(
            PlayerState player)
        {
            return player.GetZoneCount(
                    CardZone.CommittedAttack) +
                player.GetZoneCount(
                    CardZone.Resolving);
        }

        private static NowOrNeverFinalizationResult Reject(
            NowOrNeverFinalizationOutcome outcome)
        {
            return new NowOrNeverFinalizationResult(
                outcome);
        }
    }
}
