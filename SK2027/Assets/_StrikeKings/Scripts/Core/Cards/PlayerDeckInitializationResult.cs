using System;

namespace StrikeKings.Core
{
    public sealed class PlayerDeckInitializationResult
    {
        public int OwnerId { get; }

        public PlayerDeckInitializationOutcome Outcome
        {
            get;
        }

        public int RegisteredCardCount { get; }

        public bool Success =>
            Outcome ==
            PlayerDeckInitializationOutcome.Initialized;

        internal PlayerDeckInitializationResult(
            int ownerId,
            PlayerDeckInitializationOutcome outcome,
            int registeredCardCount = 0)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            if (registeredCardCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(registeredCardCount));
            }

            OwnerId = ownerId;
            Outcome = outcome;
            RegisteredCardCount = registeredCardCount;
        }
    }
}