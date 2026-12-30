using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal sealed class ReactionWindow
    {
        // Array.Empty already supplies a shared immutable zero-length array.
        // No class-owned static field or lifecycle cleanup is needed.
        private static IReadOnlyList<ReactionChoice> NoChoices =>
            Array.Empty<ReactionChoice>();

        private IReadOnlyList<ReactionChoice>
            eligibleChoices;

        private bool continuationUsed;

        private readonly ReactionTimer timer;

        // Trusted notification after an actual state transition. Standalone
        // windows have no match-owned publisher attached.
        internal event Action<ReactionWindow, GameplayEventType> OnGameplayStateCommitted;
        internal event Action<ReactionWindow, bool> OnDecisionPauseChanged;

        public int WindowId { get; }

        public int AuthorizedPlayerId { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public SpecialActivationTiming Timing { get; }

        public int? SequenceId { get; }

        public int? AttemptIndex { get; }

        public ReactionWindowState State { get; private set; }

        public ReactionWindowCloseReason CloseReason
        {
            get;
            private set;
        }

        public ReactionChoice? SelectedChoice
        {
            get;
            private set;
        }

        internal bool WasClaimed => timer.State == ReactionTimerState.Claimed;

        public double RemainingClaimSeconds =>
            timer.RemainingSeconds;

        public double ClaimDurationSeconds =>
            timer.DurationSeconds;

        public bool IsClosed =>
            State == ReactionWindowState.Closed;

        public bool IsClaimed =>
            State == ReactionWindowState.Claimed ||
            State == ReactionWindowState.Resolving;

        public IReadOnlyList<ReactionChoice> EligibleChoices =>
            IsClaimed
                ? eligibleChoices
                : NoChoices;

        internal ReactionWindow(
            int windowId,
            int authorizedPlayerId,
            int turnNumber,
            int roundNumber,
            SpecialActivationTiming timing,
            IEnumerable<ReactionChoice> choices,
            double claimDurationSeconds =
                MatchSettings.DefaultReactionClaimDurationSeconds,
            int? sequenceId = null,
            int? attemptIndex = null)
        {
            if (windowId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(windowId));
            }

            if (authorizedPlayerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(authorizedPlayerId));
            }

            if (turnNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            if (roundNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(roundNumber));
            }

            ValidateTimingContext(
                timing,
                sequenceId,
                attemptIndex);

            eligibleChoices =
                CreateChoiceSnapshot(choices);

            timer =
                new ReactionTimer(claimDurationSeconds);

            WindowId = windowId;
            AuthorizedPlayerId = authorizedPlayerId;

            TurnNumber = turnNumber;
            RoundNumber = roundNumber;

            Timing = timing;
            SequenceId = sequenceId;
            AttemptIndex = attemptIndex;

            State =
                ReactionWindowState.AwaitingReadiness;

            CloseReason =
                ReactionWindowCloseReason.None;
        }

        internal bool TryConfirmReadiness(
            int expectedWindowId,
            int playerId,
            double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!MatchesAuthorization(
                    expectedWindowId,
                    playerId) ||
                State !=
                    ReactionWindowState.AwaitingReadiness ||
                !timer.TryStart(nowSeconds))
            {
                return false;
            }

            State = ReactionWindowState.Available;

            return true;
        }

        internal bool TryAdvanceTo(
            int expectedWindowId,
            double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (WindowId != expectedWindowId ||
                State != ReactionWindowState.Available ||
                !timer.TryAdvanceTo(nowSeconds))
            {
                return false;
            }

            ProcessTimerExpiration();

            return true;
        }

        internal bool TryClaim(
            int expectedWindowId,
            int playerId,
            double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!MatchesAuthorization(
                    expectedWindowId,
                    playerId) ||
                State != ReactionWindowState.Available)
            {
                return false;
            }

            bool claimed = timer.TryClaim(nowSeconds);

            if (!claimed)
            {
                ProcessTimerExpiration();
                return false;
            }

            State = ReactionWindowState.Claimed;
            OnDecisionPauseChanged?.Invoke(this, true);
            OnGameplayStateCommitted?.Invoke(this, GameplayEventType.ReactionWindowClaimed);

            return true;
        }

        internal bool TryBeginResolution(
            int expectedWindowId,
            int playerId,
            ReactionChoice choice)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!MatchesAuthorization(
                    expectedWindowId,
                    playerId) ||
                State != ReactionWindowState.Claimed ||
                !ContainsChoice(choice))
            {
                return false;
            }

            SelectedChoice = choice;

            State = ReactionWindowState.Resolving;
            OnDecisionPauseChanged?.Invoke(this, false);

            return true;
        }

        internal bool TryRejectUncommittedChoice(
            int expectedWindowId,
            ReactionChoice expectedChoice)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!MatchesSelectedChoice(
                    expectedWindowId,
                    expectedChoice))
            {
                return false;
            }

            SelectedChoice = null;

            State = ReactionWindowState.Claimed;
            OnDecisionPauseChanged?.Invoke(this, true);

            return true;
        }

        internal bool TryCompleteResolution(
            int expectedWindowId,
            ReactionChoice expectedChoice)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!MatchesSelectedChoice(
                    expectedWindowId,
                    expectedChoice))
            {
                return false;
            }

            Close(
                ReactionWindowCloseReason.Resolved);

            return true;
        }

        // The original claim remains in force. The manager
        // authorizes the exception using finalized Special
        // evidence and the fighter's round allowance.
        internal bool TryContinueAfterResolution(
            int expectedWindowId,
            ReactionChoice expectedChoice,
            IEnumerable<ReactionChoice> nextChoices)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (continuationUsed ||
                !MatchesSelectedChoice(
                    expectedWindowId,
                    expectedChoice))
            {
                return false;
            }

            IReadOnlyList<ReactionChoice> snapshot;

            try
            {
                snapshot = CreateChoiceSnapshot(nextChoices);
            }
            catch (ArgumentException)
            {
                return false;
            }

            foreach (ReactionChoice nextChoice in snapshot)
            {
                // Neither variant of an already completed
                // card may be offered again in this window.
                if (nextChoice.CardInstanceId ==
                    expectedChoice.CardInstanceId)
                {
                    return false;
                }
            }

            eligibleChoices = snapshot;
            continuationUsed = true;
            SelectedChoice = null;
            State = ReactionWindowState.Claimed;
            OnDecisionPauseChanged?.Invoke(this, true);

            // Do not start, advance, cancel or replace timer.
            return true;
        }

        internal bool TryDecline(
            int expectedWindowId,
            int playerId,
            double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!MatchesAuthorization(
                    expectedWindowId,
                    playerId))
            {
                return false;
            }

            if (State == ReactionWindowState.Available)
            {
                if (!TryAdvanceTo(
                        expectedWindowId,
                        nowSeconds) ||
                    IsClosed)
                {
                    return false;
                }
            }
            else if (State != ReactionWindowState.Claimed)
            {
                return false;
            }

            Close(
                ReactionWindowCloseReason.Declined);

            return true;
        }

        internal bool TryCancel(int expectedWindowId)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (WindowId != expectedWindowId ||
                IsClosed ||
                State == ReactionWindowState.Resolving)
            {
                return false;
            }

            Close(
                ReactionWindowCloseReason.Cancelled);

            return true;
        }

        private bool MatchesAuthorization(
            int expectedWindowId,
            int playerId)
        {
            return WindowId == expectedWindowId &&
                   AuthorizedPlayerId == playerId;
        }

        private bool MatchesSelectedChoice(
            int expectedWindowId,
            ReactionChoice expectedChoice)
        {
            return WindowId == expectedWindowId &&
                   State == ReactionWindowState.Resolving &&
                   SelectedChoice.HasValue &&
                   SelectedChoice.Value.Equals(expectedChoice);
        }

        private bool ContainsChoice(
            ReactionChoice choice)
        {
            if (!choice.IsValid)
            {
                return false;
            }

            foreach (ReactionChoice eligible in
                     eligibleChoices)
            {
                if (eligible.Equals(choice))
                {
                    return true;
                }
            }

            return false;
        }

        private void ProcessTimerExpiration()
        {
            if (timer.State ==
                ReactionTimerState.Expired)
            {
                Close(
                    ReactionWindowCloseReason.Expired);
            }
        }

        private void Close(
            ReactionWindowCloseReason reason)
        {
            timer.TryCancel();

            SelectedChoice = null;

            CloseReason = reason;

            bool wasPaused = State == ReactionWindowState.Claimed;
            State = ReactionWindowState.Closed;
            if (wasPaused) OnDecisionPauseChanged?.Invoke(this, false);

            // Resolved is per committed selection (including Greg's first
            // selection), not a separate window event.
            switch (reason)
            {
                case ReactionWindowCloseReason.Declined:
                    OnGameplayStateCommitted?.Invoke(this, GameplayEventType.ReactionWindowDeclined);
                    break;
                case ReactionWindowCloseReason.Expired:
                    OnGameplayStateCommitted?.Invoke(this, GameplayEventType.ReactionWindowTimedOut);
                    break;
                case ReactionWindowCloseReason.Cancelled:
                    OnGameplayStateCommitted?.Invoke(this, GameplayEventType.ReactionWindowCanceled);
                    break;
            }
        }

        private static IReadOnlyList<ReactionChoice>
            CreateChoiceSnapshot(
                IEnumerable<ReactionChoice> choices)
        {
            if (choices == null)
            {
                throw new ArgumentNullException(
                    nameof(choices));
            }

            var snapshot =
                new List<ReactionChoice>();

            var uniqueChoices =
                new HashSet<ReactionChoice>();

            foreach (ReactionChoice choice in choices)
            {
                if (!choice.IsValid)
                {
                    throw new ArgumentException(
                        "Invalid reaction choice.",
                        nameof(choices));
                }

                if (!uniqueChoices.Add(choice))
                {
                    throw new ArgumentException(
                        "Duplicate reaction choice.",
                        nameof(choices));
                }

                snapshot.Add(choice);
            }

            if (snapshot.Count == 0)
            {
                throw new ArgumentException(
                    "A reaction window requires at least " +
                    "one eligible choice.",
                    nameof(choices));
            }

            return Array.AsReadOnly(
                snapshot.ToArray());
        }

        private static void ValidateTimingContext(
            SpecialActivationTiming timing,
            int? sequenceId,
            int? attemptIndex)
        {
            switch (timing)
            {
                case SpecialActivationTiming.OwnTurnOpenPhase:
                case SpecialActivationTiming.OpponentBeforeCommitment:

                    if (sequenceId.HasValue ||
                        attemptIndex.HasValue)
                    {
                        throw new ArgumentException(
                            "Open-phase windows cannot contain " +
                            "committed attack identity.");
                    }

                    break;

                case SpecialActivationTiming.BeforeOwnAttackAttempt:
                case SpecialActivationTiming.IncomingAttackBeforeDamage:
                case SpecialActivationTiming.AfterIncomingAttackDamage:

                    if (!sequenceId.HasValue ||
                        sequenceId.Value <= 0 ||
                        !attemptIndex.HasValue ||
                        attemptIndex.Value < 0)
                    {
                        throw new ArgumentException(
                            "Live attack windows require valid " +
                            "sequence and attempt identity.");
                    }

                    break;

                default:

                    throw new ArgumentOutOfRangeException(
                        nameof(timing));
            }
        }
    }
}
