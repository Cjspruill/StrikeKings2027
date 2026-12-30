namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private bool committedTerminalTransition;
        private bool publishedTerminalGameplayEvent;

        // MatchState is the only producer of the terminal transition.
        // Reaction cleanup can be deferred until a finalized fatal Special
        // leaves selection. Never publish a terminal history record until
        // both the committed phase exit and reaction drain are complete.
        private void TryPublishCommittedTerminalGameplayEvent()
        {
            if (IsDisposed || !committedTerminalTransition ||
                publishedTerminalGameplayEvent || !Match.IsTerminal)
                return;

            if (RequiresScheduledReactions && reactionManager != null &&
                (reactionManager.IsProcessingSelection ||
                 reactionManager.HasPendingReaction ||
                 reactionManager.HasPendingSpecialCommitment))
                return;

            if (Match.Status == MatchStatus.Completed)
            {
                int winnerIndex = GetGameplayEventPlayerIndex(Match.Winner);
                PublishGameplayRecord(GameplayEventType.MatchCompleted,
                    turnNumber: TurnNumber, roundNumber: RoundNumber,
                    sourcePlayerIndex: winnerIndex,
                    targetPlayerIndex: 1 - winnerIndex,
                    payload: new MatchCompletedGameplayEventPayload(
                        winnerIndex, Match.VictoryReason.ToString(),
                        TurnNumber, RoundNumber));
            }
            else
            {
                // The existing abort API supplies no causal reason. Record
                // a stable lifecycle classification without inventing one.
                string abortReason = TurnNumber == 0
                    ? "InitializationAborted" : "Aborted";
                PublishGameplayRecord(GameplayEventType.MatchAborted,
                    turnNumber: TurnNumber, roundNumber: RoundNumber,
                    payload: new MatchAbortedGameplayEventPayload(abortReason));
            }

            publishedTerminalGameplayEvent = true;
        }
    }
}
