using System;

namespace StrikeKings.Core
{
    internal sealed class GameplayEventObserverFailure
    {
        internal GameplayEvent Event { get; }

        internal string ObserverType { get; }

        internal string ExceptionType { get; }

        internal string ExceptionMessage { get; }

        internal GameplayEventObserverFailure(
            GameplayEvent gameplayEvent,
            IGameplayEventObserver observer,
            Exception exception)
        {
            if (gameplayEvent == null)
            {
                throw new ArgumentNullException(
                    nameof(gameplayEvent));
            }

            if (observer == null)
            {
                throw new ArgumentNullException(
                    nameof(observer));
            }

            if (exception == null)
            {
                throw new ArgumentNullException(
                    nameof(exception));
            }

            Event = gameplayEvent;

            ObserverType =
                observer.GetType().FullName ??
                observer.GetType().Name;

            ExceptionType =
                exception.GetType().FullName ??
                exception.GetType().Name;

            ExceptionMessage = ReadMessage(exception);
        }

        private static string ReadMessage(Exception exception)
        {
            try
            {
                return exception.Message ?? string.Empty;
            }
            catch (Exception)
            {
                return "Exception message unavailable.";
            }
        }
    }
}