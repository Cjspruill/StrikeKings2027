using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace StrikeKings.Analytics
{
    // Empty is an immutable process-lifetime singleton with no match state.
    // Keep the analytics assembly engine-independent.
#pragma warning disable UAL0010, UAL0013
    public sealed class AnalyticsCardStatisticsCollection
    {
        private readonly ReadOnlyCollection<AnalyticsCardStatistics>
            records;

        private readonly Dictionary<
            (int PlayerIndex, string CardId),
            AnalyticsCardStatistics> lookup;

        public static AnalyticsCardStatisticsCollection Empty { get; }
            = new AnalyticsCardStatisticsCollection(
                Array.Empty<AnalyticsCardStatistics>());
#pragma warning restore UAL0010, UAL0013

        public IReadOnlyList<AnalyticsCardStatistics> Records =>
            records;

        public int Count => records.Count;

        public AnalyticsCardStatisticsCollection(
            IEnumerable<AnalyticsCardStatistics> source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            var snapshot = new List<AnalyticsCardStatistics>();

            lookup = new Dictionary<
                (int PlayerIndex, string CardId),
                AnalyticsCardStatistics>();

            foreach (var record in source)
            {
                if (record == null)
                    throw new ArgumentException(
                        "Card statistics cannot contain null records.",
                        nameof(source));

                var key = (record.PlayerIndex, record.CardId);

                if (lookup.ContainsKey(key))
                    throw new ArgumentException(
                        "Duplicate player and card identifier.",
                        nameof(source));

                lookup.Add(key, record);
                snapshot.Add(record);
            }

            snapshot.Sort(CompareRecords);

            records = snapshot.AsReadOnly();
        }

        public bool TryGetStatistics(
            int playerIndex,
            string cardId,
            out AnalyticsCardStatistics statistics)
        {
            ValidatePlayerIndex(playerIndex);

            if (string.IsNullOrWhiteSpace(cardId))
                throw new ArgumentException(
                    "Card ID is required.",
                    nameof(cardId));

            return lookup.TryGetValue(
                (playerIndex, cardId),
                out statistics);
        }

        public IReadOnlyList<AnalyticsCardStatistics>
            GetPlayerStatistics(int playerIndex)
        {
            ValidatePlayerIndex(playerIndex);

            var result = new List<AnalyticsCardStatistics>();

            foreach (var record in records)
            {
                if (record.PlayerIndex == playerIndex)
                    result.Add(record);
            }

            return result.AsReadOnly();
        }

        private static int CompareRecords(
            AnalyticsCardStatistics first,
            AnalyticsCardStatistics second)
        {
            int playerComparison =
                first.PlayerIndex.CompareTo(second.PlayerIndex);

            if (playerComparison != 0)
                return playerComparison;

            return StringComparer.Ordinal.Compare(
                first.CardId,
                second.CardId);
        }

        private static void ValidatePlayerIndex(int playerIndex)
        {
            if (playerIndex < 0 || playerIndex > 1)
                throw new ArgumentOutOfRangeException(
                    nameof(playerIndex));
        }
    }
}