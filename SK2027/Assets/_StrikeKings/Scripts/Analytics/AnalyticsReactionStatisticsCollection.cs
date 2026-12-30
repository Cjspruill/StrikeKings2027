using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace StrikeKings.Analytics
{
    // Empty is an immutable process-lifetime singleton with no match state.
    // Keep the analytics assembly engine-independent.
#pragma warning disable UAL0010, UAL0013
    public sealed class AnalyticsReactionStatisticsCollection
    {
        private readonly ReadOnlyCollection<AnalyticsReactionStatistics>
            records;

        private readonly Dictionary<int, AnalyticsReactionStatistics>
            lookup;

        public static AnalyticsReactionStatisticsCollection Empty { get; }
            = new AnalyticsReactionStatisticsCollection(
                Array.Empty<AnalyticsReactionStatistics>());
#pragma warning restore UAL0010, UAL0013

        public IReadOnlyList<AnalyticsReactionStatistics> Records =>
            records;

        public int Count => records.Count;

        public AnalyticsReactionStatisticsCollection(
            IEnumerable<AnalyticsReactionStatistics> source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            var snapshot = new List<AnalyticsReactionStatistics>();

            lookup =
                new Dictionary<int, AnalyticsReactionStatistics>();

            foreach (var record in source)
            {
                if (record == null)
                    throw new ArgumentException(
                        "Reaction statistics cannot contain null records.",
                        nameof(source));

                if (lookup.ContainsKey(record.PlayerIndex))
                    throw new ArgumentException(
                        "Duplicate participant reaction statistics.",
                        nameof(source));

                lookup.Add(record.PlayerIndex, record);
                snapshot.Add(record);
            }

            snapshot.Sort((first, second) =>
                first.PlayerIndex.CompareTo(second.PlayerIndex));

            records = snapshot.AsReadOnly();
        }

        public bool TryGetStatistics(
            int playerIndex,
            out AnalyticsReactionStatistics statistics)
        {
            ValidatePlayerIndex(playerIndex);

            return lookup.TryGetValue(
                playerIndex,
                out statistics);
        }

        private static void ValidatePlayerIndex(int playerIndex)
        {
            if (playerIndex < 0 || playerIndex > 1)
                throw new ArgumentOutOfRangeException(
                    nameof(playerIndex));
        }
    }
}