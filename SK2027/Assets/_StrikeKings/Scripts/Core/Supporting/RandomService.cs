using System;

namespace StrikeKings.Core
{
    public sealed class RandomService
    {
        private readonly Random playerOneDeckRandom;
        private readonly Random playerTwoDeckRandom;

        private readonly Random gameplayRandom;
        private readonly Random planningRandom;
        private readonly Random nonGameplayRandom;

        public int Seed { get; }

        internal int OpeningPlayerIndex { get; }

        public RandomService(int seed)
        {
            Seed = seed;

            var seedSource = new Random(seed);

            // Preserve the existing match initialization
            // seed sequence.
            OpeningPlayerIndex = seedSource.Next(0, 2);

            playerOneDeckRandom =
                new GuardedDeckRandom(seedSource.Next());

            playerTwoDeckRandom =
                new GuardedDeckRandom(seedSource.Next());

            // Independent additional random streams.
            gameplayRandom =
                new Random(seedSource.Next());

            planningRandom =
                new Random(seedSource.Next());

            nonGameplayRandom =
                new Random(seedSource.Next());
        }

        internal Random GetDeckRandom(
            int participantIndex)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            return participantIndex switch
            {
                0 => playerOneDeckRandom,
                1 => playerTwoDeckRandom,

                _ => throw new ArgumentOutOfRangeException(
                    nameof(participantIndex))
            };
        }

        internal int NextGameplay(
            int minInclusive,
            int maxExclusive)
        {
            return Next(
                gameplayRandom,
                minInclusive,
                maxExclusive);
        }

        internal int NextPlanning(
            int minInclusive,
            int maxExclusive)
        {
            return Next(
                planningRandom,
                minInclusive,
                maxExclusive);
        }

        internal int NextNonGameplay(
            int minInclusive,
            int maxExclusive)
        {
            return Next(
                nonGameplayRandom,
                minInclusive,
                maxExclusive);
        }

        private static int Next(
            Random stream,
            int minInclusive,
            int maxExclusive)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxExclusive),
                    "Maximum must exceed minimum.");
            }

            return stream.Next(
                minInclusive,
                maxExclusive);
        }
        // Keep the original seeded Random as the implementation. The
        // wrapper only protects its exposed, cacheable handle.
        private sealed class GuardedDeckRandom : Random
        {
            private readonly Random inner;

            internal GuardedDeckRandom(int seed) : base(0)
            {
                inner = new Random(seed);
            }

            public override int Next()
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                return inner.Next();
            }

            public override int Next(int maxValue)
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                return inner.Next(maxValue);
            }

            public override int Next(int minValue, int maxValue)
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                return inner.Next(minValue, maxValue);
            }

            public override double NextDouble()
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                return inner.NextDouble();
            }

            public override void NextBytes(byte[] buffer)
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                inner.NextBytes(buffer);
            }

#if NET_STANDARD_2_1 || NETSTANDARD2_1
            public override void NextBytes(Span<byte> buffer)
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                inner.NextBytes(buffer);
            }
#endif

            protected override double Sample()
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                return inner.NextDouble();
            }
        }
    }
}
