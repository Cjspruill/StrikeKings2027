using System;

namespace StrikeKings.Core
{
    public sealed class TurnDrawResult
    {
        public int OwnerId { get; }

        public PlayerCardOperationOutcome Outcome
        {
            get;
        }

        public DrawSequenceResult DrawResult
        {
            get;
        }

        public int BaseRequestedCount { get; }

        public bool AdditionalDrawRequested { get; }

        public bool AdditionalDrawResolved { get; }

        public int RequestedCount =>
            BaseRequestedCount +
            (AdditionalDrawRequested ? 1 : 0);

        public int DrawnCount =>
            DrawResult?.DrawnCount ?? 0;

        public int RemainingCount =>
            RequestedCount - DrawnCount;

        public int EnergySpent =>
            DrawResult?.EnergySpent ?? 0;

        public int DurabilityLost =>
            DrawResult?.DurabilityLost ?? 0;

        public bool Success =>
            Outcome ==
            PlayerCardOperationOutcome.Completed;

        public bool IsDefeated =>
            Outcome ==
            PlayerCardOperationOutcome.PlayerDefeated;

        internal TurnDrawResult(
            int ownerId,
            PlayerCardOperationOutcome outcome,
            int baseRequestedCount,
            bool additionalDrawRequested = false,
            bool additionalDrawResolved = false,
            DrawSequenceResult drawResult = null)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            if (baseRequestedCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(baseRequestedCount));
            }

            OwnerId = ownerId;
            Outcome = outcome;
            BaseRequestedCount = baseRequestedCount;
            AdditionalDrawRequested =
                additionalDrawRequested;

            AdditionalDrawResolved =
                additionalDrawResolved;

            DrawResult = drawResult;
        }
    }
}