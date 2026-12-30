namespace StrikeKings.Core
{
    internal sealed partial class ReactionManager
    {
        internal bool HasUnfinalizedPendingCommitment =>
            pendingCommitment != null && !pendingCommitment.IsFinalized;

        internal bool OwnsPendingVictory(SpecialCardFinalization finalization)
        {
            return finalization != null && isProcessingSelection &&
                   activeWindow != null &&
                   activeWindow.State == ReactionWindowState.Resolving &&
                   pendingCommitment != null &&
                   pendingCommitment.IsFinalized &&
                   ReferenceEquals(pendingCommitment.Finalization, finalization);
        }

        internal void CancelInvalidScheduledContext()
        {
            if (!controller.RequiresScheduledReactions ||
                !controller.IsAuthorizedReactionManager(this) ||
                activeWindow == null || activeWindow.IsClosed ||
                activeWindow.State == ReactionWindowState.Resolving ||
                isProcessingSelection || HasPendingSpecialCommitment)
                return;

            // No arbitrary cancellation of valid player decisions;
            // this is only a stale-context recovery path.
            if (!IsUsableContext(activeContext) ||
                !controller.IsCurrentScheduledReactionContext(this))
                activeWindow.TryCancel(activeWindow.WindowId);
        }

        // Terminal path, called only by the match-owned scheduler.
        // It does NOT execute, roll back or discard a committed card.
        internal bool TryPrepareTerminalClosure()
        {
            if (!controller.RequiresScheduledReactions ||
                !controller.IsAuthorizedReactionManager(this) ||
                !Match.IsTerminal || isProcessingSelection ||
                activeWindow == null || HasUnfinalizedPendingCommitment)
                return false;

            if (pendingCommitment != null)
            {
                // Handles the case where pending resource victory
                // completes through an evidence-based recovery command.
                SpecialCardFinalization finalization = pendingCommitment.Finalization;
                if (finalization == null)
                    return false;

                if (!activeWindow.IsClosed)
                {
                    if (activeWindow.State != ReactionWindowState.Resolving ||
                        !activeWindow.SelectedChoice.HasValue ||
                        !activeWindow.TryCompleteResolution(
                            activeWindow.WindowId, activeWindow.SelectedChoice.Value))
                        return false;
                }

                RecordResolvedGameplayReaction(finalization);

                if (!completedSpecials.Contains(finalization))
                    completedSpecials.Add(finalization);

                ClearPendingSelection();
            }

            // Already resolved/declined/expired closures retain
            // their actual reason and all previously completed Specials.
            if (activeWindow.IsClosed)
                return true;

            return activeWindow.TryCancel(activeWindow.WindowId);
        }
    }
}

