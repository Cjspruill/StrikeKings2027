namespace StrikeKings.Core
{
    internal sealed partial class ReactionManager
    {
        // Query the same live ownership and validation contracts used by
        // submission. The claim deadline is checked against trusted time
        // by the scheduler / actual submission, never by this query.
        internal bool CanSubmitReactionDecision(
            int playerId,
            int expectedWindowId,
            GameCommandType type,
            ReactionChoice? choice = null)
        {
            if (isProcessingSelection ||
                HasPendingSpecialCommitment ||
                controller.IsExecutingCommand ||
                controller.IsInitializingMatch ||
                controller.ZoneManager.IsPublishingChanges ||
                !controller.IsAuthorizedReactionManager(this) ||
                !MatchesWindow(expectedWindowId) ||
                !IsUsableContext(activeContext) ||
                (controller.RequiresScheduledReactions &&
                 !controller.IsCurrentScheduledReactionContext(this)))
            {
                return false;
            }

            switch (type)
            {
                case GameCommandType.ConfirmReactionReadiness:
                    return !choice.HasValue &&
                           ownership.IsAwaitingReadiness &&
                           ownership.IsReactionOwner(expectedWindowId, playerId) &&
                           HasRemainingLegalOffer();

                case GameCommandType.ClaimReaction:
                    return !choice.HasValue &&
                           ownership.CanClaimReaction(expectedWindowId, playerId) &&
                           HasRemainingLegalOffer();

                case GameCommandType.SelectReactionChoice:
                    return choice.HasValue &&
                           ownership.CanSelectReactionChoice(expectedWindowId, playerId) &&
                           validator.TryValidateSelection(
                               activeContext, activeWindow, expectedWindowId,
                               playerId, choice.Value, out _);

                case GameCommandType.DeclineReaction:
                    return !choice.HasValue &&
                           ownership.CanDeclineReaction(expectedWindowId, playerId);

                default:
                    return false;
            }
        }
    }
}
