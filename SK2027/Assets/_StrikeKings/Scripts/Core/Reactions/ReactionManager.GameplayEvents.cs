using System;

namespace StrikeKings.Core
{
    internal sealed partial class ReactionManager
    {
        // Match-local selection identities. Unlike window identities, these
        // distinguish Greg's two selections in a single claimed window.
        private long nextGameplayReactionId = 1;
        private SpecialCardCommitment pendingGameplayCommitment;
        private ReactionGameplayEventPayload pendingGameplayReaction;
        private bool pendingGameplayResolved;

        private void PublishDecisionPauseChanged(ReactionWindow window, bool paused)
        {
            if (ReferenceEquals(activeWindow, window) && activeContext != null &&
                activeContext.MatchesWindow(window))
                controller.NotifyReactionDecisionPause(this, paused);
        }

        private void PublishReactionWindowState(ReactionWindow window, GameplayEventType eventType)
        {
            if (!ReferenceEquals(activeWindow, window) ||
                activeContext == null || !activeContext.MatchesWindow(window))
                return;

            controller.PublishCommittedReactionEvent(this, activeContext, eventType,
                new ReactionWindowGameplayEventPayload(window.WindowId,
                    activeContext.Timing.ToString(),
                    activeContext.SequenceId, activeContext.AttemptIndex));
        }

        private void RecordSubmittedGameplayReaction(SpecialCardCommitment commitment)
        {
            if (commitment == null || activeWindow == null || activeContext == null ||
                pendingGameplayCommitment != null)
                return;

            string reactionType = "Special:" + commitment.Special;
            if (commitment.Special == SpecialType.FightOrFlight)
                reactionType += ":" + commitment.Choice;
            string cardId = string.IsNullOrWhiteSpace(commitment.Card.CardId)
                ? "__missing_card_id__" : commitment.Card.CardId;

            // The immutable payload is retained even when the gameplay
            // operation needs subsequent finalization or victory recovery.
            pendingGameplayCommitment = commitment;
            pendingGameplayReaction = new ReactionGameplayEventPayload(
                activeWindow.WindowId, nextGameplayReactionId++,
                reactionType, cardId, commitment.CardInstanceId);
            pendingGameplayResolved = false;

            controller.PublishCommittedReactionEvent(this, activeContext,
                GameplayEventType.ReactionSubmitted, pendingGameplayReaction);
        }

        private void RecordResolvedGameplayReaction(SpecialCardFinalization finalization)
        {
            if (finalization == null || !finalization.Commitment.IsFinalized ||
                !ReferenceEquals(finalization.Commitment, pendingGameplayCommitment) ||
                pendingGameplayReaction == null || pendingGameplayResolved)
                return;

            // Resolved is the terminal selection lifecycle, not a guarantee
            // that the effect succeeded. Genuine effect activation is
            // recorded separately in the effect pipeline.
            pendingGameplayResolved = true;
            controller.PublishCommittedReactionEvent(this, activeContext,
                GameplayEventType.ReactionResolved, pendingGameplayReaction);
        }

        private void ClearPendingGameplayReaction()
        {
            pendingGameplayCommitment = null;
            pendingGameplayReaction = null;
            pendingGameplayResolved = false;
        }
    }
}
