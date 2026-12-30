using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        // Trusted diagnostics/analytics only: no dispatcher or live mutable
        // match state is passed to an observer. The existing dispatcher owns
        // observer uniqueness, ordering, history and exception isolation.
        internal bool RegisterGameplayObserver(IGameplayEventObserver observer)
        {
            if (GameplayObserverMutationGuard.IsActive || IsDisposed || Match.IsTerminal)
                return false;
            return gameplayEvents.RegisterObserver(observer);
        }

        internal bool UnregisterGameplayObserver(IGameplayEventObserver observer)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return false;
            return gameplayEvents.UnregisterObserver(observer);
        }

        internal bool IsNotifyingGameplayObservers => gameplayEvents.IsNotifyingObservers;

        // Authenticate the exact immutable committed event while the private
        // dispatcher is notifying. No history copy, observer exposure, or
        // gameplay state mutation is required.
        internal bool IsCurrentGameplayObserverEvent(GameplayEvent entry) =>
            entry != null && gameplayEvents.IsNotifyingObservers &&
            ReferenceEquals(gameplayEvents.LastPublishedEvent, entry);


        private void PublishGameplayRecord(GameplayEventType eventType,
            int turnNumber, int roundNumber, int? sourcePlayerIndex = null,
            int? targetPlayerIndex = null, GameplayEventPayload payload = null)
        {
            // Reject reentrant publication before history or sequence changes.
            // A single main-thread scope also blocks cross-match mutations
            // attempted synchronously by an observer.
            GameplayObserverMutationGuard.ThrowIfActive();
            if (IsDisposed || publishedTerminalGameplayEvent)
                return;

            GameplayObserverMutationGuard.Enter();
            try
            {
                gameplayEvents.Publish(eventType, turnNumber, roundNumber,
                    sourcePlayerIndex, targetPlayerIndex, payload);
            }
            finally
            {
                GameplayObserverMutationGuard.Exit();
            }
        }
    }
}
