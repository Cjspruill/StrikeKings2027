namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private ReactionManager reactionManager;

        // Match-owned gameplay authority. Isolated manager
        // fixtures can still construct their own test manager.
        internal ReactionManager Reactions =>
            reactionManager ??
            (reactionManager = new ReactionManager(this));

        public bool HasPendingReactionDecision =>
            !IsDisposed &&
            reactionManager != null &&
            (reactionManager.HasPendingReaction ||
             reactionManager.HasPendingClosure ||
             reactionManager.IsProcessingSelection ||
             reactionManager.HasPendingSpecialCommitment);

        // Ordinary progress is suspended until the window's
        // closure has been consumed. Dedicated victory recovery
        // continues to use the original phase command guard.
        private MatchCommandOutcome? GetGameplayCommandBlockReason()
        {
            MatchCommandOutcome? blocked =
                GetPhaseCommandBlockReason();

            if (blocked.HasValue &&
                blocked.Value !=
                    MatchCommandOutcome.ResolutionInProgress)
            {
                return blocked;
            }

            if (HasPendingReactionDecision)
            {
                return MatchCommandOutcome.PendingReaction;
            }

            return blocked;
        }
    }
}

