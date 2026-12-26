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
                new Random(seedSource.Next());

            playerTwoDeckRandom =
                new Random(seedSource.Next());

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
    }
}