using System;

namespace StrikeKings.Core
{
    public sealed partial class TurnManager
    {
        public MatchState Match { get; }

        public int LastInitializedTurnNumber
        {
            get;
            private set;
        }

        public int LastInitializedRoundNumber
        {
            get;
            private set;
        }

        public bool IsCurrentTurnInitialized =>
            Match.IsActive &&
            Match.TurnNumber > 0 &&
            LastInitializedTurnNumber ==
                Match.TurnNumber;

        public TurnManager(MatchState match)
        {
            Match = match ??
                throw new ArgumentNullException(
                    nameof(match));
        }

        public bool IsPlayerTurn(int playerId)
        {
            return Match.IsActive &&
                Match.ActivePlayerId == playerId;
        }

        #region Turn Initialization

        internal bool TryInitializeCurrentTurn()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!Match.IsActive ||
                Match.IsResolving ||
                Match.CurrentPhase != MatchPhase.BeginDraw ||
                Match.ActivePlayer == null)
            {
                return false;
            }

            if (!AreParticipantsAvailable())
                return false;

            if (LastInitializedTurnNumber == int.MaxValue ||
                Match.TurnNumber !=
                    LastInitializedTurnNumber + 1)
            {
                return false;
            }

            // Initialization must occur before turn draw.
            if (Match.ActivePlayer.CardOperations
                    .LastResolvedTurnNumber >=
                Match.TurnNumber)
            {
                return false;
            }

            if (Match.RoundNumber < 1 ||
                Match.RoundNumber <
                    LastInitializedRoundNumber ||
                (long)Match.RoundNumber >
                    (long)LastInitializedRoundNumber + 1)
            {
                return false;
            }

            bool beginsNewRound =
                Match.RoundNumber >
                    LastInitializedRoundNumber;

            if (!TryBindCurrentTurnEffectLifetimes())
            {
                return false;
            }

            if (beginsNewRound)
            {
                InitializeRound();
            }

            InitializeOwnerTurn(
                Match.ActivePlayer);

            LastInitializedTurnNumber =
                Match.TurnNumber;

            return true;
        }

        private void InitializeRound()
        {
            Match.PlayerOne.AbilityController
                .OnRoundStarted();

            Match.PlayerTwo.AbilityController
                .OnRoundStarted();

            LastInitializedRoundNumber =
                Match.RoundNumber;
        }

        private void InitializeOwnerTurn(
      PlayerState player)
        {
            player.AbilityController
                .OnOwnerTurnStarted();

            player.Energy
                .OnOwnerTurnStarted();

            BindCurrentTurnPlacementModifiers(player);
        }

        #endregion

        #region Turn Progression

        internal bool TryAdvanceTurn()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!Match.IsActive ||
                Match.IsResolving ||
                Match.CurrentPhase != MatchPhase.End ||
                Match.ActivePlayer == null ||
                Match.OpeningPlayer == null)
            {
                return false;
            }

            // An uninitialized turn cannot be completed.
            if (!IsCurrentTurnInitialized)
                return false;

            if (!AreParticipantsAvailable())
                return false;

            if (Match.TurnNumber == int.MaxValue)
                return false;

            PlayerState nextPlayer =
                Match.GetOpponent(
                    Match.ActivePlayer.PlayerId);

            bool beginsNewRound = ReferenceEquals(
                nextPlayer,
                Match.OpeningPlayer);

            if (beginsNewRound &&
                Match.RoundNumber == int.MaxValue)
            {
                return false;
            }

            int nextTurnNumber =
                Match.TurnNumber + 1;

            int nextRoundNumber =
       beginsNewRound
           ? Match.RoundNumber + 1
           : Match.RoundNumber;

            if (!TryExpireOutgoingTurnEffectLifetimes(
                beginsNewRound))
            {
                return false;
            }

            return Match.TryBeginNextTurn(
                nextPlayer.PlayerId,
                nextTurnNumber,
                nextRoundNumber);
        }

        #endregion

        #region Validation

        internal bool AreParticipantsAvailable()
        {
            return IsParticipantAvailable(
                Match.PlayerOne) &&
                IsParticipantAvailable(
                    Match.PlayerTwo);
        }

        private static bool IsParticipantAvailable(
            PlayerState player)
        {
            return !player.IsDisposed &&
                player.IsActive &&
                !player.Cards.IsDisposed &&
                !player.Cards.Deck.IsDisposed;
        }

        #endregion
    }
}
