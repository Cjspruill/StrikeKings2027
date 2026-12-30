using System;

namespace StrikeKings.Core
{
    public sealed class PhaseChangedGameplayEventPayload
        : GameplayEventPayload
    {
        public string PreviousPhase { get; }

        public string CurrentPhase { get; }

        public PhaseChangedGameplayEventPayload(
            string previousPhase,
            string currentPhase)
        {
            if (string.IsNullOrWhiteSpace(previousPhase))
            {
                throw new ArgumentException(
                    "Previous phase is required.",
                    nameof(previousPhase));
            }

            if (string.IsNullOrWhiteSpace(currentPhase))
            {
                throw new ArgumentException(
                    "Current phase is required.",
                    nameof(currentPhase));
            }

            if (string.Equals(
                previousPhase,
                currentPhase,
                StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "The current phase must differ " +
                    "from the previous phase.",
                    nameof(currentPhase));
            }

            PreviousPhase = previousPhase;
            CurrentPhase = currentPhase;
        }
    }
}