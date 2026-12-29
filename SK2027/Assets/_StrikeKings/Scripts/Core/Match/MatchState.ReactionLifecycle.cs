using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchState
    {
        private Func<MatchStatus, bool> canSealReactionLifecycle;
        private Action onReactionMatchTerminated;

        internal void AttachReactionLifecycle(
            Func<MatchStatus, bool> canSeal,
            Action onTerminated)
        {
            if (canSeal == null)
                throw new ArgumentNullException(nameof(canSeal));
            if (onTerminated == null)
                throw new ArgumentNullException(nameof(onTerminated));

            if (Status != MatchStatus.NotStarted ||
                canSealReactionLifecycle != null ||
                onReactionMatchTerminated != null)
                throw new InvalidOperationException(
                    "Reaction lifecycle can only be installed before initialization.");

            canSealReactionLifecycle = canSeal;
            onReactionMatchTerminated = onTerminated;
        }

        private bool CanSealReactionLifecycle(MatchStatus status)
        {
            return canSealReactionLifecycle == null ||
                   canSealReactionLifecycle(status);
        }

        private void NotifyReactionMatchTerminated()
        {
            onReactionMatchTerminated?.Invoke();
        }
    }
}
