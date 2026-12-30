using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        // Internal synchronous observation only. No new gameplay event,
        // mutation permission, timing input or public reaction state.
        private Action<bool> decisionPauseObservers;

        internal bool RegisterDecisionPauseObserver(Action<bool> observer)
        {
            if (observer == null || IsDisposed || Status != MatchStatus.NotStarted ||
                GameplayEventCount != 0 || GameplayObserverMutationGuard.IsActive)
                return false;
            if (decisionPauseObservers != null)
                foreach (var existing in decisionPauseObservers.GetInvocationList())
                    if (existing.Equals(observer)) return false;
            decisionPauseObservers += observer;
            return true;
        }

        internal void UnregisterDecisionPauseObserver(Action<bool> observer)
        {
            if (!GameplayObserverMutationGuard.IsActive)
                decisionPauseObservers -= observer;
        }

        internal void NotifyReactionDecisionPause(ReactionManager manager, bool paused)
        {
            if (IsDisposed || !ReferenceEquals(reactionManager, manager) ||
                decisionPauseObservers == null || GameplayObserverMutationGuard.IsActive)
                return;
            GameplayObserverMutationGuard.Enter();
            try
            {
                foreach (Action<bool> observer in decisionPauseObservers.GetInvocationList())
                {
                    try { observer(paused); }
                    catch { /* Observational faults never affect gameplay. */ }
                }
            }
            finally { GameplayObserverMutationGuard.Exit(); }
        }
    }
}
