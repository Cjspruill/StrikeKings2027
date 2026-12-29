namespace StrikeKings.Core
{
    internal sealed partial class CommandProcessor
    {
        // Trusted host query: same authority and context as GetLegalActions.
        // Call RefreshDecision with the trusted time before asking for a
        // decision. This query neither advances gameplay time nor runs RNG.
        // The caller independently assigns the recipient; it must not use
        // an arbitrary ID supplied by a human/AI decision implementation.
        internal bool TryGetDecisionSnapshot(
            int requestingPlayerId, out PlayerDecisionSnapshot snapshot)
        {
            snapshot = null;

            int? decisionOwner = DecisionOwnerId;
            if (!decisionOwner.HasValue || decisionOwner.Value != requestingPlayerId)
                return false;

            var actions = GetLegalActions(requestingPlayerId);
            if (!actions.Context.IsValid || !actions.HasActions ||
                !TryReadDecisionStamp(out var stamp) ||
                stamp.Owner != requestingPlayerId ||
                !issuedContext.HasValue || issuedContext.Value != actions.Context ||
                !issuedStamp.HasValue || !issuedStamp.Value.Equals(stamp))
                return false;

            if (!controller.Match.TryGetPlayer(requestingPlayerId, out PlayerState self) ||
                self.IsDisposed || !self.IsActive ||
                controller.ActivePlayer == null)
                return false;

            var opponent = controller.Match.GetOpponent(requestingPlayerId);
            if (opponent == null || opponent.IsDisposed)
                return false;

            PlayerDecisionReaction reaction = null;
            if (controller.HasPendingReactionDecision &&
                !controller.Reactions.TryCaptureParticipantReaction(requestingPlayerId, out reaction))
                return false;

            // Fail closed if a future extension ever puts a private card
            // payload in an unclaimed action list. No choice data should
            // escape before a claim or during pass-control readiness.
            if (reaction != null && reaction.State != ReactionWindowState.Claimed)
            {
                if (actions.RequiredCleanupDiscardCount.HasValue ||
                    actions.EligibleMandatoryCleanupCardIds.Count != 0)
                    return false;

                foreach (var action in actions.Commands)
                {
                    if (action.Type != GameCommandType.ConfirmReactionReadiness &&
                        action.Type != GameCommandType.ClaimReaction &&
                        action.Type != GameCommandType.DeclineReaction)
                        return false;
                }
            }

            snapshot = new PlayerDecisionSnapshot(actions, self, opponent,
                controller.ActivePlayer.PlayerId, reaction);
            return true;
        }
    }
}
