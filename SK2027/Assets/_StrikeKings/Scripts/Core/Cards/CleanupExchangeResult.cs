using System;

namespace StrikeKings.Core
{
    public sealed class CleanupExchangeResult
    {
        public int OwnerId { get; }

        public int TurnNumber { get; }

        public PlayerCardOperationOutcome Outcome
        {
            get;
        }

        public CardInstance DiscardedCard { get; }

        public DrawSequenceResult DrawResult { get; }

        public bool WasDiscarded =>
            DiscardedCard != null;

        public int DrawnCount =>
            DrawResult?.DrawnCount ?? 0;

        public CardInstance ReplacementCard =>
            DrawnCount > 0
                ? DrawResult.DrawnCards[0]
                : null;

        public int EnergySpent =>
            DrawResult?.EnergySpent ?? 0;

        public int DurabilityLost =>
            DrawResult?.DurabilityLost ?? 0;

        public bool Success =>
            Outcome ==
            PlayerCardOperationOutcome.Completed;

        public bool WasSkipped =>
            Outcome ==
            PlayerCardOperationOutcome.Skipped;

        public bool WasCancelled =>
            Outcome ==
            PlayerCardOperationOutcome.Cancelled;

        public bool IsDefeated =>
            Outcome ==
            PlayerCardOperationOutcome.PlayerDefeated;

        internal CleanupExchangeResult(
            int ownerId,
            int turnNumber,
            PlayerCardOperationOutcome outcome,
            CardInstance discardedCard = null,
            DrawSequenceResult drawResult = null)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            OwnerId = ownerId;
            TurnNumber = turnNumber;
            Outcome = outcome;
            DiscardedCard = discardedCard;
            DrawResult = drawResult;
        }
    }
}