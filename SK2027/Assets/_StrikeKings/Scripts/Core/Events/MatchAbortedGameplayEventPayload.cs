using System;

namespace StrikeKings.Core
{
    public sealed class MatchAbortedGameplayEventPayload
        : GameplayEventPayload
    {
        public string AbortReason { get; }

        public MatchAbortedGameplayEventPayload(
            string abortReason)
        {
            if (string.IsNullOrWhiteSpace(abortReason))
            {
                throw new ArgumentException(
                    "Abort reason is required.",
                    nameof(abortReason));
            }

            AbortReason = abortReason;
        }
    }
}