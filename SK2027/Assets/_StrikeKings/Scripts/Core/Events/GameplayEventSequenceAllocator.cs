using System;

namespace StrikeKings.Core
{
    internal sealed class GameplayEventSequenceAllocator
    {
        internal long LastAllocatedSequenceNumber { get; private set; }

        internal bool IsExhausted =>
            LastAllocatedSequenceNumber == long.MaxValue;

        internal GameplayEventSequenceAllocator(
            long lastAllocatedSequenceNumber = 0)
        {
            if (lastAllocatedSequenceNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(lastAllocatedSequenceNumber));
            }

            LastAllocatedSequenceNumber =
                lastAllocatedSequenceNumber;
        }

        internal long PeekNext()
        {
            if (IsExhausted)
            {
                throw new InvalidOperationException(
                    "Gameplay event sequence is exhausted.");
            }

            return LastAllocatedSequenceNumber + 1;
        }

        internal long AllocateNext()
        {
            long next = PeekNext();

            LastAllocatedSequenceNumber = next;

            return next;
        }
    }
}