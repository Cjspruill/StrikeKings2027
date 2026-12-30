using System;
using System.Collections.Generic;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // Counts accepted events, not inferred occurrences. Source seat is the
    // publisher's source, not necessarily an affected player or the winner.
    public sealed class AnalyticsEventCount
    {
        public GameplayEventType EventType { get; }
        public long PlayerOneSource { get; }
        public long PlayerTwoSource { get; }
        public long UnattributedSource { get; }
        public long Total => PlayerOneSource + PlayerTwoSource + UnattributedSource;

        internal AnalyticsEventCount(GameplayEventType type, long first, long second, long unattributed)
        {
            EventType = type;
            PlayerOneSource = first;
            PlayerTwoSource = second;
            UnattributedSource = unattributed;
        }
    }

    // Sparse, deterministic, immutable snapshot of accepted event frequencies.
    // No raw event, payload, timestamps, card identity or decision data retained.
    public sealed class AnalyticsEventTally
    {
        public IReadOnlyList<AnalyticsEventCount> Records { get; }
        public long TotalEvents { get; }

        internal AnalyticsEventTally(List<AnalyticsEventCount> records)
        {
            Records = Array.AsReadOnly(records.ToArray());
            long total = 0;
            foreach (var record in Records)
                total += record.Total;
            TotalEvents = total;
        }

        public long GetCount(GameplayEventType type)
        {
            foreach (var record in Records)
                if (record.EventType == type) return record.Total;
            return 0;
        }

        // null denotes match-level/unattributed source, not all participants.
        public long GetSourceCount(GameplayEventType type, int? playerIndex)
        {
            if (playerIndex.HasValue && playerIndex.Value != 0 && playerIndex.Value != 1)
                throw new ArgumentOutOfRangeException(nameof(playerIndex));
            foreach (var record in Records)
            {
                if (record.EventType != type) continue;
                return playerIndex == 0 ? record.PlayerOneSource :
                    playerIndex == 1 ? record.PlayerTwoSource : record.UnattributedSource;
            }
            return 0;
        }
    }

    internal sealed class AnalyticsEventTallyAccumulator
    {
        private readonly Dictionary<GameplayEventType, long[]> counts = new Dictionary<GameplayEventType, long[]>();
        private long lastSequence;

        internal void Accumulate(GameplayEvent entry)
        {
            if (entry == null || entry.SequenceNumber <= lastSequence) return;
            lastSequence = entry.SequenceNumber;
            if (!counts.TryGetValue(entry.EventType, out long[] slots))
            {
                slots = new long[3];
                counts.Add(entry.EventType, slots);
            }
            int slot = entry.SourcePlayerIndex == 0 ? 0 : entry.SourcePlayerIndex == 1 ? 1 : 2;
            slots[slot]++;
        }

        internal AnalyticsEventTally CreateSnapshot()
        {
            var keys = new List<GameplayEventType>(counts.Keys);
            keys.Sort();
            var records = new List<AnalyticsEventCount>(keys.Count);
            foreach (var key in keys)
            {
                long[] slots = counts[key];
                records.Add(new AnalyticsEventCount(key, slots[0], slots[1], slots[2]));
            }
            return new AnalyticsEventTally(records);
        }
    }

    public sealed partial class AnalyticsRecorder
    {
        private AnalyticsEventTallyAccumulator eventTallyAccumulator;

        // Null before attachment; empty until first accepted event. Once
        // closed, reuse the terminal/prefix snapshot instead of live counters.
        public AnalyticsEventTally EventTally => CaptureClosure != null
            ? CaptureClosure.EventTally : eventTallyAccumulator?.CreateSnapshot();
    }
}
