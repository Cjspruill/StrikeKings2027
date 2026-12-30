using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchState
    {
        // Optional, controller-owned instrumentation. Standalone MatchState
        // instances retain their original behavior and have no event history.
        private readonly Action<MatchPhase, int, int, PlayerState>
            onCommittedTransition;

        public MatchSettings Settings { get; }

        public PlayerState PlayerOne { get; }

        public PlayerState PlayerTwo { get; }

        public CardZoneManager ZoneManager =>
            PlayerOne.ZoneManager;

        public MatchMode Mode =>
            Settings.Mode;

        public MatchStatus Status { get; private set; }

        public MatchPhase CurrentPhase { get; private set; }

        public int TurnNumber { get; private set; }

        public int RoundNumber { get; private set; }

        public PlayerState OpeningPlayer { get; private set; }

        public PlayerState ActivePlayer { get; private set; }

        public PlayerState Winner { get; private set; }

        public VictoryReason VictoryReason { get; private set; }

        public bool IsResolving { get; private set; }

        public bool IsActive =>
            Status == MatchStatus.Active;

        public bool IsTerminal =>
            Status == MatchStatus.Completed ||
            Status == MatchStatus.Aborted;

        public int? ActivePlayerId =>
            ActivePlayer?.PlayerId;

        public int? OpeningPlayerId =>
            OpeningPlayer?.PlayerId;

        public int? WinnerId =>
            Winner?.PlayerId;

        public int LastAttackCommitmentTurnNumber
        {
            get;
            private set;
        }

        public bool HasCommittedAttackThisTurn =>
            IsActive &&
            TurnNumber > 0 &&
            LastAttackCommitmentTurnNumber == TurnNumber;

        public AttackCommitmentKind LastAttackCommitmentKind
        {
            get;
            private set;
        }

        public AttackCommitmentKind CurrentAttackCommitmentKind =>
            HasCommittedAttackThisTurn
                ? LastAttackCommitmentKind
                : AttackCommitmentKind.None;

        public bool HasCommittedOrdinaryAttackThisTurn =>
            CurrentAttackCommitmentKind ==
                AttackCommitmentKind.OrdinarySequence;

        public bool HasCommittedNowOrNeverThisTurn =>
            CurrentAttackCommitmentKind ==
                AttackCommitmentKind.NowOrNever;

        internal NowOrNeverFinalization
    LatestNowOrNeverFinalization
        {
            get;
            private set;
        }

        internal NowOrNeverFinalization
            CurrentNowOrNeverFinalization
        {
            get
            {
                if (!HasCommittedNowOrNeverThisTurn ||
                    LatestNowOrNeverFinalization == null ||
                    LatestNowOrNeverFinalization.TurnNumber !=
                        TurnNumber ||
                    LatestNowOrNeverFinalization.RoundNumber !=
                        RoundNumber)
                {
                    return null;
                }

                return LatestNowOrNeverFinalization;
            }
        }

        public MatchState(
            MatchSettings settings,
            PlayerState playerOne,
            PlayerState playerTwo)
            : this(settings, playerOne, playerTwo, null)
        {
        }

        internal MatchState(
            MatchSettings settings,
            PlayerState playerOne,
            PlayerState playerTwo,
            Action<MatchPhase, int, int, PlayerState> onCommittedTransition)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(
                    nameof(settings));
            }

            ValidateParticipant(
                playerOne,
                settings.PlayerOneFighter,
                nameof(playerOne));

            ValidateParticipant(
                playerTwo,
                settings.PlayerTwoFighter,
                nameof(playerTwo));

            if (playerOne.PlayerId == playerTwo.PlayerId)
            {
                throw new ArgumentException(
                    "Match participants must have unique player IDs.",
                    nameof(playerTwo));
            }

            if (!ReferenceEquals(
                playerOne.ZoneManager,
                playerTwo.ZoneManager))
            {
                throw new ArgumentException(
                    "Match participants must share a card zone manager.",
                    nameof(playerTwo));
            }

            this.onCommittedTransition = onCommittedTransition;

            Settings = settings;
            PlayerOne = playerOne;
            PlayerTwo = playerTwo;

            Status = MatchStatus.NotStarted;
            CurrentPhase = MatchPhase.None;

            TurnNumber = 0;
            RoundNumber = 0;
        }

        #region Participant Queries

        public bool ContainsPlayer(int playerId)
        {
            return TryGetPlayer(
                playerId,
                out _);
        }

        public bool TryGetPlayer(
            int playerId,
            out PlayerState player)
        {
            if (PlayerOne.PlayerId == playerId)
            {
                player = PlayerOne;
                return true;
            }

            if (PlayerTwo.PlayerId == playerId)
            {
                player = PlayerTwo;
                return true;
            }

            player = null;
            return false;
        }

        public PlayerState GetPlayer(int playerId)
        {
            if (TryGetPlayer(playerId, out var player))
                return player;

            throw new ArgumentOutOfRangeException(
                nameof(playerId),
                "Player is not a participant in this match.");
        }

        public PlayerState GetOpponent(int playerId)
        {
            if (PlayerOne.PlayerId == playerId)
                return PlayerTwo;

            if (PlayerTwo.PlayerId == playerId)
                return PlayerOne;

            throw new ArgumentOutOfRangeException(
                nameof(playerId),
                "Player is not a participant in this match.");
        }

        #endregion

        #region Match Lifecycle

        internal bool TryBeginInitialization()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (Status != MatchStatus.NotStarted)
                return false;

            if (!AreParticipantsAvailable())
                return false;

            Status = MatchStatus.Initializing;

            return true;
        }

        internal bool TryActivate(int openingPlayerId)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (Status != MatchStatus.Initializing)
                return false;

            if (!AreParticipantsAvailable())
                return false;

            if (!PlayerOne.Cards.IsStartingHandInitialized ||
                !PlayerTwo.Cards.IsStartingHandInitialized)
            {
                return false;
            }

            if (!TryGetPlayer(
                openingPlayerId,
                out PlayerState openingPlayer))
            {
                return false;
            }

            OpeningPlayer = openingPlayer;
            ActivePlayer = openingPlayer;

            TurnNumber = 1;
            RoundNumber = 1;

            CurrentPhase = MatchPhase.BeginDraw;
            Status = MatchStatus.Active;

            onCommittedTransition?.Invoke(MatchPhase.None, 0, 0, null);

            return true;
        }

        #endregion

        #region Phase Progression

        internal bool TryAdvancePhase(
            MatchPhase nextPhase)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!CanProgress())
                return false;

            bool validTransition = CurrentPhase switch
            {
                MatchPhase.BeginDraw =>
                    nextPhase == MatchPhase.EnergyPlacement,

                MatchPhase.EnergyPlacement =>
                    nextPhase == MatchPhase.Attack,

                MatchPhase.Attack =>
                    nextPhase == MatchPhase.Cleanup,

                MatchPhase.Cleanup =>
                    nextPhase == MatchPhase.End,

                _ => false
            };

            if (!validTransition)
                return false;

            MatchPhase previousPhase = CurrentPhase;
            CurrentPhase = nextPhase;

            onCommittedTransition?.Invoke(
                previousPhase, TurnNumber, RoundNumber, ActivePlayer);

            return true;
        }

        #endregion

        #region Turn Progression

        internal bool TryBeginNextTurn(
            int nextPlayerId,
            int nextTurnNumber,
            int nextRoundNumber)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!CanProgress())
                return false;

            if (CurrentPhase != MatchPhase.End)
                return false;

            if (!TryGetPlayer(
                nextPlayerId,
                out PlayerState nextPlayer))
            {
                return false;
            }

            if (ReferenceEquals(
                nextPlayer,
                ActivePlayer))
            {
                return false;
            }

            if (TurnNumber == int.MaxValue ||
                nextTurnNumber != TurnNumber + 1)
            {
                return false;
            }

            bool beginsNewRound = ReferenceEquals(
                nextPlayer,
                OpeningPlayer);

            if (beginsNewRound &&
                RoundNumber == int.MaxValue)
            {
                return false;
            }

            int expectedRoundNumber =
                beginsNewRound
                    ? RoundNumber + 1
                    : RoundNumber;

            if (nextRoundNumber != expectedRoundNumber)
                return false;

            int previousTurn = TurnNumber;
            int previousRound = RoundNumber;
            PlayerState previousPlayer = ActivePlayer;

            ActivePlayer = nextPlayer;

            TurnNumber = nextTurnNumber;
            RoundNumber = nextRoundNumber;

            CurrentPhase = MatchPhase.BeginDraw;

            onCommittedTransition?.Invoke(
                MatchPhase.End, previousTurn, previousRound, previousPlayer);

            return true;
        }

        #endregion

        #region Resolution State

        internal bool TryBeginResolution()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!CanProgress())
                return false;

            IsResolving = true;

            return true;
        }

        internal bool TryEndResolution()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!IsActive || !IsResolving)
                return false;

            IsResolving = false;

            return true;
        }

        #endregion

        #region Terminal State

        internal bool TryCompleteMatch(
            int winnerId,
            VictoryReason reason)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!IsActive || IsResolving)
                return false;

            if (!TryGetPlayer(
                winnerId,
                out PlayerState winner))
            {
                return false;
            }

            PlayerState opponent =
                GetOpponent(winnerId);

            if (winner.IsDisposed ||
                opponent.IsDisposed ||
                !winner.IsActive)
            {
                return false;
            }

            bool validOutcome = reason switch
            {
                VictoryReason.DurabilityDepleted =>
                    opponent.Durability.IsDefeated,

                VictoryReason.DeckExhaustion =>
                    opponent.Durability.IsDefeated,

                VictoryReason.NowOrNever =>
                    opponent.IsActive &&
                    CurrentPhase == MatchPhase.Attack &&
                    ReferenceEquals(winner, ActivePlayer),

                _ => false
            };

            if (!validOutcome ||
                !CanSealReactionLifecycle(MatchStatus.Completed))
                return false;

            Winner = winner;
            VictoryReason = reason;

            SealTerminalState(
                MatchStatus.Completed);

            return true;
        }

        internal bool TryAbortMatch()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (IsResolving)
                return false;

            if (Status != MatchStatus.Initializing &&
                Status != MatchStatus.Active)
            {
                return false;
            }

            if (!CanSealReactionLifecycle(MatchStatus.Aborted))
                return false;

            Winner = null;
            VictoryReason = VictoryReason.None;

            SealTerminalState(
                MatchStatus.Aborted);

            return true;
        }

        private void SealTerminalState(
     MatchStatus terminalStatus)
        {
            if (TurnNumber > 0 &&
                RoundNumber > 0)
            {
                var expiration =
                    new EffectExpirationContext(
                        EffectExpirationBoundary.MatchEnd,
                        TurnNumber,
                        RoundNumber);

                PlayerOne.Effects.ExpireAtBoundary(expiration);

                PlayerTwo.Effects.ExpireAtBoundary(expiration);
            }

            MatchPhase previousPhase = CurrentPhase;
            PlayerState previousPlayer = ActivePlayer;

            ActivePlayer = null;
            CurrentPhase = MatchPhase.None;
            IsResolving = false;

            Status = terminalStatus;
            NotifyReactionMatchTerminated();

            // Include initialization aborts (0/0, None -> None). The
            // observer distinguishes a terminal lifecycle from activation
            // and emits a phase exit only when there was an active phase.
            onCommittedTransition?.Invoke(
                previousPhase, TurnNumber, RoundNumber, previousPlayer);
        }

        #endregion

        #region Validation

        private bool CanProgress()
        {
            return IsActive &&
                !IsResolving &&
                ActivePlayer != null &&
                OpeningPlayer != null &&
                AreParticipantsAvailable();
        }

        private bool AreParticipantsAvailable()
        {
            return !PlayerOne.IsDisposed &&
                !PlayerTwo.IsDisposed &&
                PlayerOne.IsActive &&
                PlayerTwo.IsActive;
        }

        private static void ValidateParticipant(
            PlayerState player,
            FighterData expectedFighter,
            string parameterName)
        {
            if (player == null)
            {
                throw new ArgumentNullException(
                    parameterName);
            }

            if (player.IsDisposed)
            {
                throw new ArgumentException(
                    "Match participant has been disposed.",
                    parameterName);
            }

            if (!player.IsActive)
            {
                throw new ArgumentException(
                    "Match participant must be active.",
                    parameterName);
            }

            if (!ReferenceEquals(
                player.Fighter.Definition,
                expectedFighter))
            {
                throw new ArgumentException(
                    "Participant fighter does not match the match settings.",
                    parameterName);
            }
        }


        internal bool CanRecordAttackCommitment(int playerId)
        {
            return IsActive &&
                IsResolving &&
                CurrentPhase == MatchPhase.Attack &&
                ActivePlayerId == playerId &&
                TurnNumber > 0 &&
                LastAttackCommitmentTurnNumber < TurnNumber;
        }

        internal void RecordAttackCommitment(
    int playerId,
    AttackCommitmentKind kind =
        AttackCommitmentKind.OrdinarySequence)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (kind != AttackCommitmentKind.OrdinarySequence &&
    kind != AttackCommitmentKind.NowOrNever)
            {
                throw new ArgumentOutOfRangeException(nameof(kind));
            }

            if (!CanRecordAttackCommitment(playerId))
            {
                throw new InvalidOperationException(
                    "Attack commitment is not permitted.");
            }

            LastAttackCommitmentTurnNumber = TurnNumber;

            LastAttackCommitmentKind = kind;
        }

        internal void RecordNowOrNeverFinalization(
    NowOrNeverFinalization finalization)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (finalization == null ||
                !IsActive ||
                IsResolving ||
                CurrentPhase != MatchPhase.Attack ||
                !HasCommittedNowOrNeverThisTurn ||
                !ReferenceEquals(
                    finalization.Commitment.Match,
                    this) ||
                !ReferenceEquals(
                    finalization.Commitment.Finalization,
                    finalization) ||
                !finalization.Commitment.IsFinalized ||
                finalization.PlayerId != ActivePlayerId ||
                finalization.TurnNumber != TurnNumber ||
                finalization.RoundNumber != RoundNumber ||
                CurrentNowOrNeverFinalization != null)
            {
                throw new InvalidOperationException(
                    "Invalid Now or Never finalization.");
            }

            LatestNowOrNeverFinalization = finalization;
        }
        #endregion
    }
}
