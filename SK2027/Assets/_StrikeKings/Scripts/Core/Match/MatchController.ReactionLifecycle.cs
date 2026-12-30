using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        internal bool IsOwnedReactionScheduler(ReactionOpportunityScheduler scheduler)
        {
            return scheduler != null &&
                   ReferenceEquals(reactionScheduling, scheduler);
        }

        internal bool TryAuthorizeReactionOpening(
            ReactionManager manager,
            ReactionOpportunityContext context)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            return !RequiresScheduledReactions ||
                   (ReferenceEquals(reactionManager, manager) &&
                    reactionScheduling != null &&
                    reactionScheduling.TryConsumeOpenPermit(manager, context));
        }

        internal bool TryAuthorizeReactionClosure(
            ReactionManager manager, int windowId)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            return !RequiresScheduledReactions ||
                   (ReferenceEquals(reactionManager, manager) &&
                    reactionScheduling != null &&
                    reactionScheduling.TryConsumeClosurePermit(manager, windowId));
        }

        internal bool IsCurrentScheduledReactionContext(ReactionManager manager)
        {
            return IsAuthorizedReactionManager(manager) &&
                   reactionScheduling != null &&
                   reactionScheduling.IsPendingContextCurrent(manager);
        }

        internal bool TryObserveReactionTime(
            ReactionManager manager, double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            return !RequiresScheduledReactions ||
                   (IsAuthorizedReactionManager(manager) &&
                    !IsExecutingCommand && !IsInitializingMatch &&
                    !manager.IsProcessingSelection &&
                    reactionScheduling.TryObserveTimestamp(nowSeconds));
        }

        // A terminal transition must never abandon a committed
        // but not yet finalized Special. A fatal finalized Special
        // is permitted to complete the match through its own command.
        private bool CanSealReactionLifecycle(MatchStatus terminalStatus)
        {
            if (!RequiresScheduledReactions)
                return true;

            if (SpecialCards.HasActiveCommitment ||
                (reactionManager != null &&
                 reactionManager.HasUnfinalizedPendingCommitment))
                return false;

            if (reactionManager == null || !reactionManager.IsProcessingSelection)
                return true;

            return terminalStatus == MatchStatus.Completed &&
                   isDispatchingReactionVictory &&
                   reactionManager.HasPendingSpecialCommitment;
        }

        // Invoked by MatchState after sealing BOTH victory and abort.
        // Fatal Special resolution is the sole expected case where
        // sealing occurs inside an active reaction selection; defer
        // until that selection has produced and retained its evidence.
        internal void CompleteTerminalReactionLifecycle()
        {
            if (!RequiresScheduledReactions || !Match.IsTerminal ||
                reactionManager == null || reactionManager.IsProcessingSelection)
                return;

            if (reactionScheduling == null)
            {
                if (reactionManager.HasPendingReaction ||
                    reactionManager.HasPendingSpecialCommitment)
                    throw new InvalidOperationException(
                        "A terminal match has a reaction without its scheduler.");
                return;
            }

            if (!reactionScheduling.TryDrainTerminalWindow())
                throw new InvalidOperationException(
                    "Unable to release the terminal reaction window.");

            // Fatal Specials may seal the match inside selection. Only
            // publish after their deferred terminal closure is consumed.
            // Normal sealing notifies this method before the phase-exit
            // observer runs; the publication gate handles either order.
            TryPublishCommittedTerminalGameplayEvent();
        }

        private bool HasInFlightReactionSelection =>
            RequiresScheduledReactions && reactionManager != null &&
            (reactionManager.IsProcessingSelection ||
             reactionManager.HasUnfinalizedPendingCommitment);
    }
}

