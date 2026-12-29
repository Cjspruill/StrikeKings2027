using System;

namespace StrikeKings.Core
{
    public sealed class EffectActivationIdAllocator
    {
        private long nextActivationId;

        public long AllocatedCount { get; private set; }

        public long RemainingCapacity =>
            (long)int.MaxValue - nextActivationId + 1;

        public bool IsExhausted =>
            RemainingCapacity == 0;

        public EffectActivationIdAllocator(
            int startingActivationId = 1)
        {
            if (startingActivationId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(startingActivationId));
            }

            nextActivationId = startingActivationId;
        }

        internal bool TryAllocate(out int activationId)
        {
            if (IsExhausted)
            {
                activationId = 0;

                return false;
            }

            activationId = (int)nextActivationId;

            nextActivationId++;
            AllocatedCount++;

            return true;
        }
    }
}