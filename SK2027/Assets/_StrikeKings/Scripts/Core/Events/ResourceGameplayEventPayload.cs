using System;

namespace StrikeKings.Core
{
    public sealed class ResourceGameplayEventPayload
        : GameplayEventPayload
    {
        public int PreviousValue { get; }

        public int CurrentValue { get; }

        public int AmountChanged =>
            Math.Abs(CurrentValue - PreviousValue);

        public bool IsIncrease =>
            CurrentValue > PreviousValue;

        public bool IsDecrease =>
            CurrentValue < PreviousValue;

        public ResourceGameplayEventPayload(
            int previousValue,
            int currentValue)
        {
            if (previousValue < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(previousValue));
            }

            if (currentValue < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(currentValue));
            }

            if (previousValue == currentValue)
            {
                throw new ArgumentException(
                    "Resource values must represent a change.",
                    nameof(currentValue));
            }

            PreviousValue = previousValue;
            CurrentValue = currentValue;
        }
    }
}