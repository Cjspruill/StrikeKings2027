using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal sealed class GameEventDispatcher
    {
        private readonly GameplayEventFactory eventFactory;

        private readonly GameplayEventObserverRegistry
            observerRegistry;

        private readonly MatchHistory matchHistory;

        internal Guid MatchId =>
            eventFactory.MatchId;

        internal long PublishedEventCount =>
            matchHistory.Count;

        internal long LastPublishedSequenceNumber =>
            matchHistory.LastSequenceNumber;

        internal GameplayEvent LastPublishedEvent =>
            matchHistory.LastEvent;

        internal bool HasPublishedEvents =>
            matchHistory.HasEvents;

        internal bool IsSequenceExhausted =>
            eventFactory.IsSequenceExhausted;

        internal int HistoryCount =>
            matchHistory.Count;

        internal bool HasHistory =>
            matchHistory.HasEvents;

        internal int ObserverCount =>
            observerRegistry.Count;

        internal bool HasObservers =>
            observerRegistry.HasObservers;

        internal bool IsNotifyingObservers
        {
            get;
            private set;
        }

        internal GameplayEventNotificationResult
            LastNotificationResult
        {
            get;
            private set;
        }

        internal GameEventDispatcher(Guid matchId)
        {
            eventFactory =
                new GameplayEventFactory(matchId);

            observerRegistry =
                new GameplayEventObserverRegistry();

            matchHistory =
                new MatchHistory(matchId);
        }

        internal MatchHistorySnapshot CreateHistorySnapshot()
        {
            return matchHistory.CreateSnapshot();
        }

        internal bool RegisterObserver(
            IGameplayEventObserver observer)
        {
            return observerRegistry.Register(observer);
        }

        internal bool UnregisterObserver(
            IGameplayEventObserver observer)
        {
            return observerRegistry.Unregister(observer);
        }

        internal bool ContainsObserver(
            IGameplayEventObserver observer)
        {
            return observerRegistry.Contains(observer);
        }

        internal void ClearObservers()
        {
            observerRegistry.Clear();
        }

        internal IReadOnlyList<IGameplayEventObserver>
            CreateObserverSnapshot()
        {
            return observerRegistry.CreateSnapshot();
        }

        internal GameplayEvent Publish(
            GameplayEventType eventType,
            int turnNumber,
            int roundNumber,
            int? sourcePlayerIndex = null,
            int? targetPlayerIndex = null,
            GameplayEventPayload payload = null)
        {
            if (IsNotifyingObservers)
            {
                throw new InvalidOperationException(
                    "Cannot publish a gameplay event " +
                    "during observer notification.");
            }

            var gameplayEvent = eventFactory.Create(
                eventType,
                turnNumber,
                roundNumber,
                sourcePlayerIndex,
                targetPlayerIndex,
                payload);

            matchHistory.Append(gameplayEvent);

            NotifyObservers(gameplayEvent);

            return gameplayEvent;
        }

        private void NotifyObservers(
            GameplayEvent gameplayEvent)
        {
            var snapshot =
                observerRegistry.CreateSnapshot();

            var failures =
                new List<GameplayEventObserverFailure>();

            int successfulObserverCount = 0;

            IsNotifyingObservers = true;

            try
            {
                foreach (var observer in snapshot)
                {
                    try
                    {
                        observer.OnGameplayEvent(
                            gameplayEvent);

                        successfulObserverCount++;
                    }
                    catch (Exception exception)
                    {
                        failures.Add(
                            new GameplayEventObserverFailure(
                                gameplayEvent,
                                observer,
                                exception));
                    }
                }

                LastNotificationResult =
                    new GameplayEventNotificationResult(
                        gameplayEvent,
                        snapshot.Count,
                        successfulObserverCount,
                        failures);
            }
            finally
            {
                IsNotifyingObservers = false;
            }
        }
    }
}