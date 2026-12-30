using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private NowOrNeverCommitment publishedNowOrNeverAttempt;
        private bool publishedNowOrNeverOutcome;

        // An ordinary attack or Now or Never can commit only once per
        // match turn. The positive commitment turn therefore supplies
        // a stable match-local attempt ID without consuming randomness
        // or allocating additional gameplay identities.
        private void PublishNowOrNeverAttemptCommitted(NowOrNeverCommitment commitment)
        {
            if (IsDisposed || !Match.IsActive || commitment == null ||
                !ReferenceEquals(commitment.Match, Match) ||
                !NowOrNeverCommitments.OwnsCurrentCommitment(commitment) ||
                commitment.State != NowOrNeverExecutionState.Committed ||
                commitment.TurnNumber <= 0 || commitment.RoundNumber <= 0 ||
                ReferenceEquals(publishedNowOrNeverAttempt, commitment))
                return;

            // Commitment does not spend energy. Do not report a prediction
            // as expenditure or fabricate a dice result.
            PublishNowOrNeverRecord(commitment, GameplayEventType.NowOrNeverAttempted,
                new NowOrNeverGameplayEventPayload(commitment.TurnNumber, 0));
            publishedNowOrNeverAttempt = commitment;
            publishedNowOrNeverOutcome = false;
        }

        private void PublishNowOrNeverAttemptFinalized(NowOrNeverFinalization finalization)
        {
            if (IsDisposed || !Match.IsActive || finalization == null ||
                !ReferenceEquals(finalization, Match.CurrentNowOrNeverFinalization) ||
                !ReferenceEquals(finalization.Commitment, publishedNowOrNeverAttempt) ||
                !ReferenceEquals(finalization.Commitment, NowOrNeverCommitments.ActiveCommitment) ||
                !finalization.Commitment.IsFinalized || publishedNowOrNeverOutcome)
                return;

            // An aborted commitment is neither matching nor nonmatching:
            // the existing outcome schema requires two real dice. Retain
            // the Attempted record and any actual resource transactions,
            // but do not invent a Succeeded/Failed event.
            if (!finalization.WasExecuted || !finalization.HasVictoryEvidence)
            {
                publishedNowOrNeverOutcome = true;
                return;
            }

            var execution = finalization.Execution;
            PublishNowOrNeverRecord(finalization.Commitment,
                execution.HasMatchingDice ? GameplayEventType.NowOrNeverSucceeded :
                    GameplayEventType.NowOrNeverFailed,
                new NowOrNeverGameplayEventPayload(finalization.TurnNumber,
                    execution.EnergySpent, execution.FirstDie, execution.SecondDie));

            publishedNowOrNeverOutcome = true;
        }

        private void PublishNowOrNeverRecord(NowOrNeverCommitment commitment,
            GameplayEventType eventType, NowOrNeverGameplayEventPayload payload)
        {
            var source = Match.GetPlayer(commitment.PlayerId);
            var target = Match.GetOpponent(commitment.PlayerId);
            PublishGameplayRecord(eventType,
                turnNumber: commitment.TurnNumber, roundNumber: commitment.RoundNumber,
                sourcePlayerIndex: GetGameplayEventPlayerIndex(source),
                targetPlayerIndex: GetGameplayEventPlayerIndex(target),
                payload: payload);
        }
    }
}
