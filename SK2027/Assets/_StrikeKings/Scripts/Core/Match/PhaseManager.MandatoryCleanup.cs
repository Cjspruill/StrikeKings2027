using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class PhaseManager
    {
        public int LastCompletedMandatoryCleanupTurnNumber
        {
            get;
            private set;
        }

        public bool IsCurrentTurnCleanupCompleted =>
            IsCurrentTurnCleanupExchangeCompleted &&

            LastCompletedMandatoryCleanupTurnNumber ==
                Match.TurnNumber &&

            Match.ActivePlayer.CardOperations
                .IsCardCleanupComplete(
                    Match.TurnNumber);

        public bool CanResolveMandatoryCleanup(
            int playerId)
        {
            if (!CanProcessCleanupPhase(playerId))
                return false;

            if (!IsCurrentTurnCleanupExchangeCompleted)
                return false;

            return Match.ActivePlayer.CardOperations
                .CanResolveMandatoryCleanup(
                    Match.TurnNumber);
        }

        public bool CanResolveMandatoryCleanup(
            int playerId,
            IReadOnlyList<int> selectedInstanceIds)
        {
            if (!CanResolveMandatoryCleanup(playerId))
                return false;

            return Match.ActivePlayer.CardOperations
                .CanResolveMandatoryCleanup(
                    Match.TurnNumber,
                    selectedInstanceIds);
        }

        public int? GetRequiredCleanupDiscardCount(
            int playerId)
        {
            if (!CanResolveMandatoryCleanup(playerId))
                return null;

            return Match.ActivePlayer
                .RequiredCleanupDiscardCount;
        }

        public IReadOnlyList<CardInstance>
            GetEligibleMandatoryCleanupCards(
                int playerId)
        {
            if (!CanResolveMandatoryCleanup(playerId))
            {
                return Array.Empty<CardInstance>();
            }

            return Match.ActivePlayer.CardOperations
                .GetEligibleMandatoryCleanupCards(
                    Match.TurnNumber);
        }

        internal MandatoryCleanupPhaseResult
            ResolveMandatoryCleanup(
                int playerId,
                IReadOnlyList<int> selectedInstanceIds)
        {
            int turnNumber = Match.TurnNumber;

            MandatoryCleanupPhaseResult Finish(
                MandatoryCleanupPhaseOutcome outcome,
                PlayerCleanupResult cleanupResult = null,
                bool cleanupRecorded = false)
            {
                return new MandatoryCleanupPhaseResult(
                    playerId,
                    turnNumber,
                    outcome,
                    cleanupResult,
                    cleanupRecorded);
            }

            if (!CanProcessCleanupPhase(playerId))
            {
                return Finish(
                    MandatoryCleanupPhaseOutcome
                        .InvalidContext);
            }

            if (!IsCurrentTurnCleanupExchangeCompleted)
            {
                return Finish(
                    MandatoryCleanupPhaseOutcome
                        .ExchangeIncomplete);
            }

            PlayerState player = Match.ActivePlayer;

            if (LastCompletedMandatoryCleanupTurnNumber >=
                    turnNumber ||

                player.CardOperations
                    .LastResolvedMandatoryCleanupTurn >=
                    turnNumber)
            {
                return Finish(
                    MandatoryCleanupPhaseOutcome
                        .AlreadyResolved,

                    cleanupRecorded:
                        player.CardOperations
                            .IsMandatoryCleanupResolved(
                                turnNumber));
            }

            if (!Match.TryBeginResolution())
            {
                return Finish(
                    MandatoryCleanupPhaseOutcome
                        .ResolutionRejected);
            }

            PlayerCleanupResult result;

            bool resolutionEnded = false;

            try
            {
                result = player.CardOperations
                    .ResolveMandatoryCleanup(
                        turnNumber,
                        selectedInstanceIds);
            }
            finally
            {
                resolutionEnded =
                    Match.TryEndResolution();
            }

            bool recorded =
                player.CardOperations
                    .IsMandatoryCleanupResolved(
                        turnNumber);

            if (!resolutionEnded)
            {
                return Finish(
                    MandatoryCleanupPhaseOutcome
                        .ResolutionRejected,
                    result,
                    recorded);
            }

            if (!result.Success)
            {
                return Finish(
                    ConvertMandatoryCleanupOutcome(
                        result.Outcome),
                    result,
                    recorded);
            }

            if (!recorded ||
                !result.IsComplete ||

                !player.CardOperations
                    .IsCardCleanupComplete(turnNumber))
            {
                return Finish(
                    MandatoryCleanupPhaseOutcome
                        .CleanupRejected,
                    result,
                    recorded);
            }

            if (!CanProcessCleanupPhase(playerId) ||

                !Match.TryAdvancePhase(
                    MatchPhase.End))
            {
                return Finish(
                    MandatoryCleanupPhaseOutcome
                        .PhaseTransitionRejected,
                    result,
                    recorded);
            }

            LastCompletedMandatoryCleanupTurnNumber =
                turnNumber;

            return Finish(
                MandatoryCleanupPhaseOutcome.Completed,
                result,
                recorded);
        }

        private static MandatoryCleanupPhaseOutcome
            ConvertMandatoryCleanupOutcome(
                PlayerCardOperationOutcome outcome)
        {
            return outcome switch
            {
                PlayerCardOperationOutcome.InvalidCardSelection =>
                    MandatoryCleanupPhaseOutcome
                        .InvalidCardSelection,

                PlayerCardOperationOutcome.TransactionRejected =>
                    MandatoryCleanupPhaseOutcome
                        .TransactionRejected,

                PlayerCardOperationOutcome.AlreadyResolved =>
                    MandatoryCleanupPhaseOutcome
                        .AlreadyResolved,

                PlayerCardOperationOutcome.PrerequisiteNotMet =>
                    MandatoryCleanupPhaseOutcome
                        .ExchangeIncomplete,

                _ =>
                    MandatoryCleanupPhaseOutcome
                        .CleanupRejected
            };
        }
    }
}