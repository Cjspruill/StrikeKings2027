using System;

namespace StrikeKings.Analytics
{
    public sealed class AnalyticsReactionStatistics
    {
        public int PlayerIndex { get; }

        public int WindowsOffered { get; }
        public int WindowsClaimed { get; }
        public int WindowsDeclined { get; }
        public int WindowsTimedOut { get; }
        public int WindowsCanceled { get; }

        public int ReactionsSubmitted { get; }
        public int ReactionsResolved { get; }

        public double ClaimRate =>
            WindowsOffered == 0
                ? 0d
                : (double)WindowsClaimed / WindowsOffered;

        public double TimeoutRate =>
            WindowsOffered == 0
                ? 0d
                : (double)WindowsTimedOut / WindowsOffered;

        public double ReactionResolutionRate =>
            ReactionsSubmitted == 0
                ? 0d
                : (double)ReactionsResolved /
                    ReactionsSubmitted;

        public AnalyticsReactionStatistics(
            int playerIndex,
            int windowsOffered,
            int windowsClaimed,
            int windowsDeclined,
            int windowsTimedOut,
            int windowsCanceled,
            int reactionsSubmitted,
            int reactionsResolved)
        {
            if (playerIndex < 0 || playerIndex > 1)
                throw new ArgumentOutOfRangeException(
                    nameof(playerIndex));

            ValidateNonNegative(
                windowsOffered, nameof(windowsOffered));

            ValidateNonNegative(
                windowsClaimed, nameof(windowsClaimed));

            ValidateNonNegative(
                windowsDeclined, nameof(windowsDeclined));

            ValidateNonNegative(
                windowsTimedOut, nameof(windowsTimedOut));

            ValidateNonNegative(
                windowsCanceled, nameof(windowsCanceled));

            ValidateNonNegative(
                reactionsSubmitted,
                nameof(reactionsSubmitted));

            ValidateNonNegative(
                reactionsResolved,
                nameof(reactionsResolved));

            long accountedWindows =
                (long)windowsClaimed +
                windowsDeclined +
                windowsTimedOut +
                windowsCanceled;

            if (accountedWindows != windowsOffered)
            {
                throw new ArgumentException(
                    "Reaction window outcomes must equal " +
                    "the number of offered windows.",
                    nameof(windowsOffered));
            }

            if (reactionsResolved > reactionsSubmitted)
            {
                throw new ArgumentException(
                    "Resolved reactions cannot exceed " +
                    "submitted reactions.",
                    nameof(reactionsResolved));
            }

            PlayerIndex = playerIndex;

            WindowsOffered = windowsOffered;
            WindowsClaimed = windowsClaimed;
            WindowsDeclined = windowsDeclined;
            WindowsTimedOut = windowsTimedOut;
            WindowsCanceled = windowsCanceled;

            ReactionsSubmitted = reactionsSubmitted;
            ReactionsResolved = reactionsResolved;
        }

        private static void ValidateNonNegative(
            int value,
            string parameterName)
        {
            if (value < 0)
                throw new ArgumentOutOfRangeException(
                    parameterName);
        }
    }
}