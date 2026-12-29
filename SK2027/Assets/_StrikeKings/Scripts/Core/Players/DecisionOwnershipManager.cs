using System;

namespace StrikeKings.Core
{
    internal sealed class DecisionOwnershipManager
    {
        private ReactionWindow reservedWindow;

        private ReactionOpportunityContext reservedContext;

        public MatchState Match { get; }

        public bool RequiresExplicitReadiness =>
            Match.Settings.InputScheme ==
                MatchInputScheme.SharedKeyboardMouse;

        public bool HasReservedReaction =>
            reservedWindow != null;

        public int? ReservedReactionWindowId =>
            reservedWindow?.WindowId;

        public int? TurnOwnerId =>
            Match.IsActive
                ? Match.ActivePlayerId
                : null;

        public int? DecisionOwnerId
        {
            get
            {
                if (!Match.IsActive)
                {
                    return null;
                }

                if (HasReservedReaction)
                {
                    return HasCurrentReactionAuthority()
                        ? reservedWindow.AuthorizedPlayerId
                        : (int?)null;
                }

                int? activePlayerId =
                    Match.ActivePlayerId;

                return activePlayerId.HasValue &&
                       IsAvailableParticipant(
                           activePlayerId.Value)
                    ? activePlayerId
                    : null;
            }
        }

        public bool IsAwaitingReadiness =>
            HasCurrentReactionAuthority() &&
            reservedWindow.State ==
                ReactionWindowState.AwaitingReadiness;

        internal DecisionOwnershipManager(
            MatchState match)
        {
            Match = match ??
                throw new ArgumentNullException(
                    nameof(match));
        }

        internal bool CanProcessTurnDecision(
            int playerId)
        {
            return Match.IsActive &&
                   !Match.IsResolving &&
                   !HasReservedReaction &&
                   DecisionOwnerId == playerId;
        }

        internal bool TryAcquireReaction(
            ReactionOpportunityContext context,
            ReactionWindow window,
            double nowSeconds)
        {
            if (HasReservedReaction ||
                context == null ||
                window == null ||
                !context.MatchesCurrentMatch(Match) ||
                !context.MatchesWindow(window) ||
                Match.IsResolving != context.IsLiveAttack ||
                window.State !=
                    ReactionWindowState.AwaitingReadiness ||
                !IsAvailableParticipant(
                    window.AuthorizedPlayerId) ||
                !IsValidTimestamp(nowSeconds))
            {
                return false;
            }

            if (!RequiresExplicitReadiness)
            {
                if (!window.TryConfirmReadiness(
                        window.WindowId,
                        window.AuthorizedPlayerId,
                        nowSeconds))
                {
                    return false;
                }
            }

            reservedContext = context;
            reservedWindow = window;

            return true;
        }

        internal bool TryConfirmReadiness(
            int expectedWindowId,
            int playerId,
            double nowSeconds)
        {
            if (!RequiresExplicitReadiness ||
                !IsReactionOwner(
                    expectedWindowId,
                    playerId) ||
                !IsAwaitingReadiness)
            {
                return false;
            }

            return reservedWindow.TryConfirmReadiness(
                expectedWindowId,
                playerId,
                nowSeconds);
        }

        internal bool IsReactionOwner(
            int expectedWindowId,
            int playerId)
        {
            return HasCurrentReactionAuthority() &&
                   reservedWindow.WindowId ==
                       expectedWindowId &&
                   reservedWindow.AuthorizedPlayerId ==
                       playerId;
        }

        internal bool CanClaimReaction(
            int expectedWindowId,
            int playerId)
        {
            return IsReactionOwner(
                       expectedWindowId,
                       playerId) &&
                   reservedWindow.State ==
                       ReactionWindowState.Available;
        }

        internal bool CanSelectReactionChoice(
            int expectedWindowId,
            int playerId)
        {
            return IsReactionOwner(
                       expectedWindowId,
                       playerId) &&
                   reservedWindow.State ==
                       ReactionWindowState.Claimed;
        }

        internal bool CanDeclineReaction(
            int expectedWindowId,
            int playerId)
        {
            return IsReactionOwner(
                       expectedWindowId,
                       playerId) &&
                   (reservedWindow.State ==
                        ReactionWindowState.Available ||
                    reservedWindow.State ==
                        ReactionWindowState.Claimed);
        }

        internal bool TryReleaseReaction(
            ReactionWindow expectedWindow)
        {
            if (expectedWindow == null ||
                !ReferenceEquals(
                    reservedWindow,
                    expectedWindow) ||
                !expectedWindow.IsClosed)
            {
                return false;
            }

            reservedWindow = null;
            reservedContext = null;

            return true;
        }

        private bool HasCurrentReactionAuthority()
        {
            return reservedWindow != null &&
                   reservedContext != null &&
                   !reservedWindow.IsClosed &&
                   reservedContext.MatchesCurrentMatch(
                       Match) &&
                   IsAvailableParticipant(
                       reservedWindow.AuthorizedPlayerId);
        }

        private bool IsAvailableParticipant(
            int playerId)
        {
            return Match.TryGetPlayer(
                       playerId,
                       out PlayerState player) &&
                   !player.IsDisposed &&
                   player.IsActive;
        }

        private static bool IsValidTimestamp(
            double timestamp)
        {
            return !double.IsNaN(timestamp) &&
                   !double.IsInfinity(timestamp) &&
                   timestamp >= 0d;
        }
    }
}