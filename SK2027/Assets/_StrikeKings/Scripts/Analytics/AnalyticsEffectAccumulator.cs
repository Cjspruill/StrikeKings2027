using System;
using System.Collections.Generic;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // ES01–ES12: observes only the validated, committed event stream.
    // Effect IDs are exact publisher identities, including group/choice.
    internal sealed class AnalyticsEffectAccumulator
    {
        private sealed class Counters
        {
            internal int Applied, Refreshed, Triggered, Consumed, Expired, Removed;

            internal void Count(GameplayEventType type)
            {
                switch (type)
                {
                    case GameplayEventType.EffectApplied: Applied = Increment(Applied); break;
                    case GameplayEventType.EffectRefreshed: Refreshed = Increment(Refreshed); break;
                    case GameplayEventType.EffectTriggered: Triggered = Increment(Triggered); break;
                    case GameplayEventType.EffectConsumed: Consumed = Increment(Consumed); break;
                    case GameplayEventType.EffectExpired: Expired = Increment(Expired); break;
                    case GameplayEventType.EffectRemoved: Removed = Increment(Removed); break;
                }
            }

            private static int Increment(int value) =>
                value == int.MaxValue ? value : value + 1;

            internal AnalyticsEffectStatistics Snapshot(int target, string effectId) =>
                new AnalyticsEffectStatistics(target, effectId,
                    Applied, Refreshed, Triggered, Consumed, Expired, Removed);
        }

        private sealed class InstanceEvidence
        {
            internal int Source;
            internal string EffectId;
            internal string CardId;
            internal long? CardInstanceId;
            internal bool Persistent;
            internal bool Closed;
            internal Counters Aggregate;
            internal Counters Attribution;
        }

        private readonly Dictionary<(int target, string effect), Counters> records =
            new Dictionary<(int, string), Counters>();
        private readonly Dictionary<(int source, int target, string effect, string card), Counters>
            attributions = new Dictionary<(int, int, string, string), Counters>();
        // Activation IDs must not be reused by the receiving controller.
        // Include target because legacy fixture controllers use local IDs.
        private readonly Dictionary<(int target, long instance), InstanceEvidence> instances =
            new Dictionary<(int, long), InstanceEvidence>();
        // A refresh retires the old active instance silently, not an expiry
        // or removal. Use the exact qualified effect identity of that slot.
        private readonly Dictionary<(int target, string effect), InstanceEvidence> active =
            new Dictionary<(int, string), InstanceEvidence>();

        private long lastSequence;
        private bool sealedStatistics;

        internal AnalyticsEffectStatisticsCollection CreateSnapshot()
        {
            var keys = new List<(int target, string effect)>(records.Keys);
            keys.Sort((a, b) =>
            {
                int target = a.target.CompareTo(b.target);
                return target != 0 ? target : StringComparer.Ordinal.Compare(a.effect, b.effect);
            });
            var values = new List<AnalyticsEffectStatistics>(keys.Count);
            foreach (var key in keys)
                values.Add(records[key].Snapshot(key.target, key.effect));
            return new AnalyticsEffectStatisticsCollection(values);
        }

        internal IReadOnlyList<AnalyticsEffectAttributionStatistics> CreateAttributionSnapshot()
        {
            var keys = new List<(int source, int target, string effect, string card)>(attributions.Keys);
            keys.Sort((a, b) =>
            {
                int target = a.target.CompareTo(b.target);
                if (target != 0) return target;
                int effect = StringComparer.Ordinal.Compare(a.effect, b.effect);
                if (effect != 0) return effect;
                int source = a.source.CompareTo(b.source);
                return source != 0 ? source : StringComparer.Ordinal.Compare(a.card, b.card);
            });
            var values = new List<AnalyticsEffectAttributionStatistics>(keys.Count);
            foreach (var key in keys)
                values.Add(new AnalyticsEffectAttributionStatistics(key.source, key.card,
                    attributions[key].Snapshot(key.target, key.effect)));
            return values.AsReadOnly();
        }

        internal void Accumulate(GameplayEvent entry)
        {
            // The recorder already rejects foreign, duplicate, gapped or
            // post-terminal events. This independent monotonic guard also
            // protects direct accumulator callers from duplicate deliveries.
            if (sealedStatistics || entry == null || entry.SequenceNumber <= lastSequence)
                return;
            lastSequence = entry.SequenceNumber;

            if (entry.EventType == GameplayEventType.MatchCompleted ||
                entry.EventType == GameplayEventType.MatchAborted)
            {
                sealedStatistics = true;
                instances.Clear();
                active.Clear();
                return;
            }

            bool starts = entry.EventType == GameplayEventType.EffectApplied ||
                          entry.EventType == GameplayEventType.EffectRefreshed;
            bool triggers = entry.EventType == GameplayEventType.EffectTriggered;
            bool consumes = entry.EventType == GameplayEventType.EffectConsumed;
            bool closes = entry.EventType == GameplayEventType.EffectExpired ||
                          entry.EventType == GameplayEventType.EffectRemoved;
            if (!starts && !triggers && !consumes && !closes)
                return;

            if (!(entry.Payload is EffectGameplayEventPayload payload) ||
                !entry.SourcePlayerIndex.HasValue || !entry.TargetPlayerIndex.HasValue ||
                entry.SourcePlayerIndex.Value < 0 || entry.SourcePlayerIndex.Value > 1 ||
                entry.TargetPlayerIndex.Value < 0 || entry.TargetPlayerIndex.Value > 1 ||
                payload.EffectInstanceId <= 0 || string.IsNullOrWhiteSpace(payload.EffectId))
                return;

            int source = entry.SourcePlayerIndex.Value;
            int target = entry.TargetPlayerIndex.Value;
            string card = payload.HasSourceCard ? payload.SourceCardId : null;
            long? cardInstance = payload.HasSourceCard ? (long?)payload.SourceCardInstanceId : null;
            if (payload.HasSourceCard &&
                (string.IsNullOrWhiteSpace(card) || !cardInstance.HasValue || cardInstance.Value <= 0))
                return;

            var instanceKey = (target, payload.EffectInstanceId);
            var effectKey = (target, payload.EffectId);
            if (instances.TryGetValue(instanceKey, out InstanceEvidence evidence))
            {
                // All events for one activation carry its original provenance.
                // Do not reattribute mismatched records or repeat its start/end.
                if (evidence.Source != source || evidence.Closed || starts ||
                    !StringComparer.Ordinal.Equals(evidence.EffectId, payload.EffectId) ||
                    !StringComparer.Ordinal.Equals(evidence.CardId, card) ||
                    evidence.CardInstanceId != cardInstance)
                    return;

                if (!evidence.Persistent && (consumes || closes))
                    return;
            }
            else
            {
                // A trigger without a persistent start is valid for immediate
                // Specials/Finishers. No synthetic applied/expired is added.
                if (!starts && !triggers)
                    return;
                if (starts && active.TryGetValue(effectKey, out InstanceEvidence previous))
                    previous.Closed = true;

                var attributionKey = (source, target, payload.EffectId, card);
                evidence = new InstanceEvidence
                {
                    Source = source,
                    EffectId = payload.EffectId,
                    CardId = card,
                    CardInstanceId = cardInstance,
                    Persistent = starts,
                    Aggregate = GetOrCreate(records, effectKey),
                    Attribution = GetOrCreate(attributions, attributionKey)
                };
                instances.Add(instanceKey, evidence);
                if (starts)
                    active[effectKey] = evidence;
            }

            // Consumed is independent of expiration. SideStep can consume
            // defense and accuracy uses separately. Distinct committed trigger
            // or consumption events must NEVER be collapsed by instance ID.
            evidence.Aggregate.Count(entry.EventType);
            evidence.Attribution.Count(entry.EventType);
            if (closes)
            {
                evidence.Closed = true;
                if (active.TryGetValue(effectKey, out InstanceEvidence current) &&
                    ReferenceEquals(current, evidence))
                    active.Remove(effectKey);
            }
        }

        private static Counters GetOrCreate<TKey>(Dictionary<TKey, Counters> map, TKey key)
        {
            if (!map.TryGetValue(key, out Counters value))
            {
                value = new Counters();
                map.Add(key, value);
            }
            return value;
        }
    }
}
