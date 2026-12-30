using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace StrikeKings.Analytics
{
    // Empty is an immutable process-lifetime singleton with no match state.
    // Keep the analytics assembly engine-independent.
#pragma warning disable UAL0010, UAL0013
    public sealed class AnalyticsEffectStatisticsCollection
    {
        private readonly ReadOnlyCollection<AnalyticsEffectStatistics>
            records;

        private readonly Dictionary<
            (int PlayerIndex, string EffectId),
            AnalyticsEffectStatistics> lookup;

        public static AnalyticsEffectStatisticsCollection Empty { get; }
            = new AnalyticsEffectStatisticsCollection(
                Array.Empty<AnalyticsEffectStatistics>());
#pragma warning restore UAL0010, UAL0013

        public IReadOnlyList<AnalyticsEffectStatistics> Records =>
            records;

        public int Count => records.Count;

        public AnalyticsEffectStatisticsCollection(
            IEnumerable<AnalyticsEffectStatistics> source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            var snapshot = new List<AnalyticsEffectStatistics>();

            lookup = new Dictionary<
                (int PlayerIndex, string EffectId),
                AnalyticsEffectStatistics>();

            foreach (var record in source)
            {
                if (record == null)
                    throw new ArgumentException(
                        "Effect statistics cannot contain null records.",
                        nameof(source));

                var key = (record.PlayerIndex, record.EffectId);

                if (lookup.ContainsKey(key))
                    throw new ArgumentException(
                        "Duplicate player and effect identifier.",
                        nameof(source));

                lookup.Add(key, record);
                snapshot.Add(record);
            }

            snapshot.Sort(CompareRecords);

            records = snapshot.AsReadOnly();
        }

        public bool TryGetStatistics(
            int playerIndex,
            string effectId,
            out AnalyticsEffectStatistics statistics)
        {
            ValidatePlayerIndex(playerIndex);

            if (string.IsNullOrWhiteSpace(effectId))
                throw new ArgumentException(
                    "Effect ID is required.",
                    nameof(effectId));

            return lookup.TryGetValue(
                (playerIndex, effectId),
                out statistics);
        }

        public IReadOnlyList<AnalyticsEffectStatistics>
            GetPlayerStatistics(int playerIndex)
        {
            ValidatePlayerIndex(playerIndex);

            var result = new List<AnalyticsEffectStatistics>();

            foreach (var record in records)
            {
                if (record.PlayerIndex == playerIndex)
                    result.Add(record);
            }

            return result.AsReadOnly();
        }

        private static int CompareRecords(
            AnalyticsEffectStatistics first,
            AnalyticsEffectStatistics second)
        {
            int playerComparison =
                first.PlayerIndex.CompareTo(second.PlayerIndex);

            if (playerComparison != 0)
                return playerComparison;

            return StringComparer.Ordinal.Compare(
                first.EffectId,
                second.EffectId);
        }

        private static void ValidatePlayerIndex(int playerIndex)
        {
            if (playerIndex < 0 || playerIndex > 1)
                throw new ArgumentOutOfRangeException(
                    nameof(playerIndex));
        }
    }
}