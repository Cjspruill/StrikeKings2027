using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // P12 normalized local-input boundary. The physical adapter supplies
    // the paired source and a single pressed action; the presentation layer
    // supplies the exact snapshot it displayed and explicit selection.
    // The host supplies the trusted processing time, never a player payload.
    // No implicit capture, clock advancement, selection, or fallback action.
    internal sealed class PlayerInputHandler
    {
        private readonly LocalInputRouter router;

        internal PlayerInputHandler(LocalInputRouter router)
        {
            this.router = router ?? throw new ArgumentNullException(nameof(router));
        }

        internal Guid MatchId => router.MatchId;

        // Map dedicated controls only to the exact offered command.
        // Readiness does not claim, Reaction does not select a Special, and
        // Decline does not skip ordinary phases. No command is constructed.
        internal bool TryHandleAction(LocalInputDevice source,
            PlayerDecisionSnapshot displayedView, PlayerInputAction action,
            double trustedNowSeconds, out CommandProcessingResult result)
        {
            result = null;
            if (displayedView == null || displayedView.Reaction == null ||
                !ReactionOpportunityScheduler.IsValidTimestamp(trustedNowSeconds))
                return false;

            GameCommandType type;
            switch (action)
            {
                case PlayerInputAction.Reaction:
                    if (displayedView.Reaction.State != ReactionWindowState.Available)
                        return false;
                    type = GameCommandType.ClaimReaction;
                    break;
                case PlayerInputAction.Decline:
                    if (displayedView.Reaction.State != ReactionWindowState.Available &&
                        displayedView.Reaction.State != ReactionWindowState.Claimed)
                        return false;
                    type = GameCommandType.DeclineReaction;
                    break;
                case PlayerInputAction.Readiness:
                    if (displayedView.Reaction.State != ReactionWindowState.AwaitingReadiness)
                        return false;
                    type = GameCommandType.ConfirmReactionReadiness;
                    break;
                default:
                    return false;
            }

            GameCommand offered = null;
            foreach (var candidate in displayedView.LegalActions.Commands)
            {
                if (candidate.Type != type) continue;
                if (offered != null) return false; // ambiguous, fail closed
                offered = candidate;
            }

            return offered != null && router.TrySubmitAction(source, displayedView,
                offered, trustedNowSeconds, out result);
        }

        // Selection itself is presentation-only. Confirmation must carry
        // the exact offered command from that view; no default action when
        // selection is absent. Dedicated controls use TryHandleAction.
        internal bool TryConfirmSelection(LocalInputDevice source,
            PlayerDecisionSnapshot displayedView, GameCommand selectedCommand,
            double trustedNowSeconds, out CommandProcessingResult result)
        {
            result = null;
            if (displayedView == null || selectedCommand == null ||
                !displayedView.PrivateCardsVisible || !ReactionOpportunityScheduler.IsValidTimestamp(trustedNowSeconds))
                return false;

            switch (selectedCommand.Type)
            {
                case GameCommandType.ClaimReaction:
                case GameCommandType.DeclineReaction:
                case GameCommandType.ConfirmReactionReadiness:
                    return false;
            }

            return router.TrySubmitAction(source, displayedView, selectedCommand,
                trustedNowSeconds, out result);
        }

        // Compact mandatory cleanup is not an arbitrary command or an
        // implicit choice. Even an empty selection requires explicit confirm.
        // Ordered IDs and the required count are checked by P02/P10/P07.
        internal bool TryConfirmMandatoryCleanup(LocalInputDevice source,
            PlayerDecisionSnapshot displayedView, IReadOnlyList<int> selectedIds,
            double trustedNowSeconds, out CommandProcessingResult result)
        {
            result = null;
            if (displayedView == null || selectedIds == null ||
                !displayedView.PrivateCardsVisible || !ReactionOpportunityScheduler.IsValidTimestamp(trustedNowSeconds))
                return false;

            return router.TrySubmitMandatoryCleanup(source, displayedView, selectedIds,
                trustedNowSeconds, out result);
        }

    }
}
