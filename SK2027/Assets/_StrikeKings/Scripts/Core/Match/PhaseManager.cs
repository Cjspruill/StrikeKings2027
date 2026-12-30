using System;

namespace StrikeKings.Core
{
    public sealed partial class PhaseManager
    {
        public MatchState Match { get; }

        public TurnManager TurnManager { get; }

        public PhaseManager(
            MatchState match,
            TurnManager turnManager)
        {
            if (match == null)
            {
                throw new ArgumentNullException(
                    nameof(match));
            }

            if (turnManager == null)
            {
                throw new ArgumentNullException(
                    nameof(turnManager));
            }

            if (!ReferenceEquals(
                match,
                turnManager.Match))
            {
                throw new ArgumentException(
                    "Phase manager and turn manager must share the same match.",
                    nameof(turnManager));
            }

            Match = match;
            TurnManager = turnManager;
        }

        #region Phase Queries

        public bool IsCurrentPhase(
            MatchPhase phase)
        {
            return Match.IsActive &&
                phase != MatchPhase.None &&
                Match.CurrentPhase == phase;
        }

        public bool CanProcessOwnTurnPhase(
            int playerId,
            MatchPhase expectedPhase)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!IsCurrentPhase(expectedPhase))
                return false;

            if (Match.IsResolving)
                return false;

            if (!TurnManager.IsPlayerTurn(playerId))
                return false;

            if (!TurnManager.AreParticipantsAvailable())
                return false;

            if (expectedPhase != MatchPhase.BeginDraw &&
                !TurnManager.IsCurrentTurnInitialized)
            {
                return false;
            }

            return true;
        }

        #endregion

        #region BeginDraw Phase

        internal BeginDrawPhaseResult ResolveBeginDraw(
            int playerId)
        {
            int turnNumber = Match.TurnNumber;

            BeginDrawPhaseResult Finish(
                BeginDrawPhaseOutcome outcome,
                TurnDrawResult drawResult = null,
                bool drawRecorded = false)
            {
                return new BeginDrawPhaseResult(
                    playerId,
                    turnNumber,
                    outcome,
                    drawResult,
                    drawRecorded);
            }

            if (!CanProcessOwnTurnPhase(
                playerId,
                MatchPhase.BeginDraw))
            {
                return Finish(
                    BeginDrawPhaseOutcome.InvalidContext);
            }

            PlayerState player = Match.ActivePlayer;

            if (player.CardOperations
                    .LastResolvedTurnNumber >= turnNumber)
            {
                return Finish(
                    BeginDrawPhaseOutcome.DrawAlreadyResolved,
                    drawRecorded:
                        player.CardOperations
                            .LastResolvedTurnNumber ==
                        turnNumber);
            }

            if (!TurnManager.IsCurrentTurnInitialized &&
                !TurnManager.TryInitializeCurrentTurn())
            {
                return Finish(
                    BeginDrawPhaseOutcome
                        .TurnInitializationRejected);
            }

            if (!Match.TryBeginResolution())
            {
                return Finish(
                    BeginDrawPhaseOutcome.ResolutionRejected);
            }

            TurnDrawResult result;

            bool resolutionEnded = false;

            try
            {
                result = player.CardOperations
                    .ResolveTurnDraw(turnNumber);
            }
            finally
            {
                resolutionEnded =
                    Match.TryEndResolution();
            }

            bool recorded =
                player.CardOperations
                    .LastResolvedTurnNumber ==
                turnNumber;

            if (!resolutionEnded)
            {
                return Finish(
                    BeginDrawPhaseOutcome.ResolutionRejected,
                    result,
                    recorded);
            }

            if (result.IsDefeated)
            {
                return Finish(
                    BeginDrawPhaseOutcome.PlayerDefeated,
                    result,
                    recorded);
            }

            bool acceptedDraw =
                result.Outcome ==
                    PlayerCardOperationOutcome.Completed ||
                result.Outcome ==
                    PlayerCardOperationOutcome.CardsUnavailable;

            if (!acceptedDraw || !recorded)
            {
                return Finish(
                    BeginDrawPhaseOutcome.DrawRejected,
                    result,
                    recorded);
            }

            if (!TurnManager.AreParticipantsAvailable() ||
                !Match.TryAdvancePhase(
                    MatchPhase.EnergyPlacement))
            {
                return Finish(
                    BeginDrawPhaseOutcome
                        .PhaseTransitionRejected,
                    result,
                    recorded);
            }

            return Finish(
                BeginDrawPhaseOutcome.Completed,
                result,
                recorded);
        }

        #endregion
    }
}
