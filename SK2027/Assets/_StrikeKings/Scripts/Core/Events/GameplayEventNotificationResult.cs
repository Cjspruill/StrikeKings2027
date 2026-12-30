using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal sealed class GameplayEventNotificationResult
    {
        internal GameplayEvent Event { get; }

        internal int AttemptedObserverCount { get; }

        internal int SuccessfulObserverCount { get; }

        internal int FailedObserverCount =>
            Failures.Count;

        internal bool HasFailures =>
            FailedObserverCount > 0;

        internal bool AllObserversSucceeded =>
            !HasFailures;

        internal IReadOnlyList<GameplayEventObserverFailure>
            Failures
        { get; }

        internal GameplayEventNotificationResult(
            GameplayEvent gameplayEvent,
            int attemptedObserverCount,
            int successfulObserverCount,
            IEnumerable<GameplayEventObserverFailure> failures)
        {
            if (gameplayEvent == null)
            {
                throw new ArgumentNullException(
                    nameof(gameplayEvent));
            }

            if (attemptedObserverCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attemptedObserverCount));
            }

            if (successfulObserverCount < 0 ||
                successfulObserverCount > attemptedObserverCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(successfulObserverCount));
            }

            if (failures == null)
            {
                throw new ArgumentNullException(
                    nameof(failures));
            }

            var copy =
                new List<GameplayEventObserverFailure>();

            foreach (var failure in failures)
            {
                if (failure == null)
                {
                    throw new ArgumentException(
                        "Failure entries cannot be null.",
                        nameof(failures));
                }

                if (!ReferenceEquals(
                    failure.Event,
                    gameplayEvent))
                {
                    throw new ArgumentException(
                        "Failure belongs to a different event.",
                        nameof(failures));
                }

                copy.Add(failure);
            }

            if ((long)successfulObserverCount + copy.Count !=
                attemptedObserverCount)
            {
                throw new ArgumentException(
                    "Notification counts are inconsistent.",
                    nameof(failures));
            }

            Event = gameplayEvent;

            AttemptedObserverCount =
                attemptedObserverCount;

            SuccessfulObserverCount =
                successfulObserverCount;

            Failures = copy.AsReadOnly();
        }
    }
}