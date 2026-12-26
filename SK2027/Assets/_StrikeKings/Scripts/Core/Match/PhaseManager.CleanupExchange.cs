using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class PhaseManager
    {
        public int LastCompletedCleanupExchangeTurnNumber
        {
            get;
            private set;
        }

        public bool IsCurrentTurnCleanupExchangeCompleted =>
            Match.IsActive &&
            Match.TurnNumber > 0 &&
            Match.ActivePlayer != null &&
            LastCompletedCleanupExchangeTurnNumber ==
                Match.TurnNumber &&

            Match.ActivePlayer.CardOperations
                .IsCleanupExchangeResolved(
                    Match.TurnNumber);

        public IReadOnlyList<CardInstance>
            GetEligibleCleanupExchangeCards(
                int playerId)
        {
            if (!CanProcessCleanupPhase(playerId))
            {
                return Array.Empty<CardInstance>();
            }

            return Match.ActivePlayer.CardOperations
                .GetEligibleCleanupExchangeCards(
                    Match.TurnNumber,
                    FailedNowOrNeverThisTurn);
        }

        public bool CanOfferCleanupExchange(
            int playerId)
        {
            return GetEligibleCleanupExchangeCards(
                playerId).Count > 0;
        }

        internal CleanupExchangePhaseResult
            ResolveCleanupExchange(
                int playerId,
                int? selectedInstanceId)
        {
            int turnNumber = Match.TurnNumber;

            CleanupExchangePhaseResult Finish(
                CleanupExchangePhaseOutcome outcome,
                CleanupExchangeResult exchangeResult = null,
                bool exchangeRecorded = false)
            {
                return new CleanupExchangePhaseResult(
                    playerId,
                    turnNumber,
                    selectedInstanceId,
                    outcome,
                    exchangeResult,
                    exchangeRecorded);
            }

            if (!CanProcessCleanupPhase(playerId))
            {
                return Finish(
                    CleanupExchangePhaseOutcome
                        .InvalidContext);
            }

            PlayerState player = Match.ActivePlayer;

            if (LastCompletedCleanupExchangeTurnNumber >=
                    turnNumber ||

                player.CardOperations
                    .LastResolvedCleanupExchangeTurn >=
                    turnNumber)
            {
                return Finish(
                    CleanupExchangePhaseOutcome
                        .AlreadyResolved,

                    exchangeRecorded:
                        player.CardOperations
                            .IsCleanupExchangeResolved(
                                turnNumber));
            }

            bool failedNowOrNever =
                FailedNowOrNeverThisTurn;

            if (!Match.TryBeginResolution())
            {
                return Finish(
                    CleanupExchangePhaseOutcome
                        .ResolutionRejected);
            }

            CleanupExchangeResult result;

            bool resolutionEnded = false;

            try
            {
                result =
                    player.CardOperations
                        .ResolveCleanupExchange(
                            turnNumber,
                            selectedInstanceId,
                            failedNowOrNever);
            }
            finally
            {
                resolutionEnded =
                    Match.TryEndResolution();
            }

            bool recorded =
                player.CardOperations
                    .IsCleanupExchangeResolved(
                        turnNumber);

            if (!resolutionEnded)
            {
                return Finish(
                    CleanupExchangePhaseOutcome
                        .ResolutionRejected,
                    result,
                    recorded);
            }

            CleanupExchangePhaseOutcome outcome =
                ConvertCleanupExchangeOutcome(
                    result.Outcome);

            bool accepted =
                outcome ==
                    CleanupExchangePhaseOutcome.Completed ||

                outcome ==
                    CleanupExchangePhaseOutcome.Declined ||

                outcome ==
                    CleanupExchangePhaseOutcome.Skipped;

            if (accepted)
            {
                if (!recorded)
                {
                    return Finish(
                        CleanupExchangePhaseOutcome
                            .ExchangeRejected,
                        result,
                        false);
                }

                LastCompletedCleanupExchangeTurnNumber =
                    turnNumber;
            }

            return Finish(
                outcome,
                result,
                recorded);
        }

        private static CleanupExchangePhaseOutcome
            ConvertCleanupExchangeOutcome(
                PlayerCardOperationOutcome outcome)
        {
            return outcome switch
            {
                PlayerCardOperationOutcome.Completed or
                PlayerCardOperationOutcome.CardsUnavailable =>
                    CleanupExchangePhaseOutcome.Completed,

                PlayerCardOperationOutcome.Cancelled =>
                    CleanupExchangePhaseOutcome.Declined,

                PlayerCardOperationOutcome.Skipped =>
                    CleanupExchangePhaseOutcome.Skipped,

                PlayerCardOperationOutcome.AlreadyResolved =>
                    CleanupExchangePhaseOutcome.AlreadyResolved,

                PlayerCardOperationOutcome.InvalidCardSelection =>
                    CleanupExchangePhaseOutcome
                        .InvalidCardSelection,

                PlayerCardOperationOutcome.TransactionRejected =>
                    CleanupExchangePhaseOutcome
                        .TransactionRejected,

                PlayerCardOperationOutcome.PlayerDefeated =>
                    CleanupExchangePhaseOutcome.PlayerDefeated,

                _ =>
                    CleanupExchangePhaseOutcome.ExchangeRejected
            };
        }

        private bool CanProcessCleanupPhase(
            int playerId)
        {
            if (!CanProcessOwnTurnPhase(
                playerId,
                MatchPhase.Cleanup))
            {
                return false;
            }

            if (!IsCurrentTurnAttackPhaseCompleted)
                return false;

            if (Match.ActivePlayer.CardOperations
                    .LastResolvedTurnNumber !=
                Match.TurnNumber)
            {
                return false;
            }

            return !HasUnresolvedCards();
        }
    }
}