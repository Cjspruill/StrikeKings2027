using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class CardInstanceIdAllocator
    {
        private long nextInstanceId;

        public long AllocatedCount { get; private set; }

        public long RemainingCapacity =>
            (long)int.MaxValue - nextInstanceId + 1;

        public bool IsExhausted =>
            RemainingCapacity == 0;

        public CardInstanceIdAllocator(
            int startingInstanceId = 1)
        {
            if (startingInstanceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(startingInstanceId));
            }

            nextInstanceId = startingInstanceId;
        }

        public bool CanAllocate(int count)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(count));
            }

            return count <= RemainingCapacity;
        }

        internal int Allocate()
        {
            EnsureCapacity(1);

            int instanceId = (int)nextInstanceId;

            nextInstanceId++;
            AllocatedCount++;

            return instanceId;
        }

        internal IReadOnlyList<int> AllocateBatch(
            int count)
        {
            EnsureCapacity(count);

            if (count == 0)
            {
                return Array.Empty<int>();
            }

            var instanceIds = new List<int>(count);

            for (int i = 0; i < count; i++)
            {
                instanceIds.Add(
                    (int)(nextInstanceId + i));
            }

            IReadOnlyList<int> result =
                instanceIds.AsReadOnly();

            nextInstanceId += count;
            AllocatedCount += count;

            return result;
        }

        private void EnsureCapacity(int count)
        {
            if (!CanAllocate(count))
            {
                throw new InvalidOperationException(
                    "Card instance ID capacity exhausted.");
            }
        }
    }
}