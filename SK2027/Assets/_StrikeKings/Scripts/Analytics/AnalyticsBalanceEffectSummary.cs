using System;
using System.Collections.Generic;
using System.Linq;

namespace StrikeKings.Analytics
{
    // Observed lifecycle events, not causal efficacy or effect opportunity.
    // Refreshes are new applications of a slot, not removals of old instances.
    public sealed class AnalyticsBalanceEffectMetrics
    {
        public int AvailableMatchCount { get; }
        public int ObservedMatchCount { get; }
        public int AppliedMatchCount { get; }
        public int RefreshedMatchCount { get; }
        public int ActivatedMatchCount { get; }
        public int TriggeredMatchCount { get; }
        public int ConsumedMatchCount { get; }
        public int ExpiredMatchCount { get; }
        public int RemovedMatchCount { get; }
        public int WinsWhenTriggered { get; }
        public int LossesWhenTriggered { get; }
        public int TriggeredWinRateDenominator => WinsWhenTriggered + LossesWhenTriggered;
        public double? TriggeredWinRate => Divide(WinsWhenTriggered, TriggeredWinRateDenominator);

        public long TimesApplied { get; }
        public long TimesRefreshed { get; }
        public long TimesTriggered { get; }
        public long TimesConsumed { get; }
        public long TimesExpired { get; }
        public long TimesRemoved { get; }
        public long TotalActivations => TimesApplied + TimesRefreshed;

        public double? AppliedMatchRate => Divide(AppliedMatchCount, AvailableMatchCount);
        public double? ActivatedMatchRate => Divide(ActivatedMatchCount, AvailableMatchCount);
        public double? TriggeredMatchRate => Divide(TriggeredMatchCount, AvailableMatchCount);
        public double? AverageApplicationsPerAvailableMatch => Divide(TimesApplied, AvailableMatchCount);
        public double? AverageRefreshesPerAvailableMatch => Divide(TimesRefreshed, AvailableMatchCount);
        public double? AverageTriggersPerAvailableMatch => Divide(TimesTriggered, AvailableMatchCount);
        public double? AverageConsumptionsPerAvailableMatch => Divide(TimesConsumed, AvailableMatchCount);
        public double? AverageExpirationsPerAvailableMatch => Divide(TimesExpired, AvailableMatchCount);
        public double? AverageRemovalsPerAvailableMatch => Divide(TimesRemoved, AvailableMatchCount);
        public double? RefreshShareOfActivations => Divide(TimesRefreshed, TotalActivations);

        // Independent event ratios: repeated triggers/consumptions may exceed
        // one per activation. Immediate effects can trigger without a start.
        // Expiration and consumption need not be mutually exclusive.
        public double? TriggersPerActivation => Divide(TimesTriggered, TotalActivations);
        public double? ConsumptionsPerActivation => Divide(TimesConsumed, TotalActivations);
        public double? ExpirationsPerActivation => Divide(TimesExpired, TotalActivations);
        public double? RemovalsPerActivation => Divide(TimesRemoved, TotalActivations);

        internal AnalyticsBalanceEffectMetrics(int available, AnalyticsEffectBalanceAccumulator.Counters c)
        {
            AvailableMatchCount = available;
            ObservedMatchCount = c.Observed;
            AppliedMatchCount = c.AppliedMatches;
            RefreshedMatchCount = c.RefreshedMatches;
            ActivatedMatchCount = c.ActivatedMatches;
            TriggeredMatchCount = c.TriggeredMatches;
            ConsumedMatchCount = c.ConsumedMatches;
            ExpiredMatchCount = c.ExpiredMatches;
            RemovedMatchCount = c.RemovedMatches;
            WinsWhenTriggered = c.Wins;
            LossesWhenTriggered = c.Losses;
            TimesApplied = c.Applied;
            TimesRefreshed = c.Refreshed;
            TimesTriggered = c.Triggered;
            TimesConsumed = c.Consumed;
            TimesExpired = c.Expired;
            TimesRemoved = c.Removed;
        }

        private static double? Divide(long numerator, long denominator) =>
            denominator == 0 ? (double?)null : (double)numerator / denominator;
    }

    // Primary aggregate uses the affected seat (not necessarily the caster).
    // Triggered wins/losses are from that target seat's perspective.
    public sealed class AnalyticsBalanceEffectSummary
    {
        public int TargetPlayerIndex { get; }
        public string EffectId { get; }
        public string TargetFighterId { get; }
        public string TargetControllerType { get; }
        public string TargetAIDifficulty { get; }
        public bool IsTargetOpeningSeat { get; }
        public AnalyticsBalanceEffectMetrics Metrics { get; }

        internal AnalyticsBalanceEffectSummary(AnalyticsBalanceCohortKey key, int target, string id,
            int available, AnalyticsEffectBalanceAccumulator.Counters c)
        {
            TargetPlayerIndex = target;
            EffectId = id;
            TargetFighterId = target == 0 ? key.PlayerOneFighterId : key.PlayerTwoFighterId;
            TargetControllerType = target == 0 ? key.PlayerOneControllerType : key.PlayerTwoControllerType;
            TargetAIDifficulty = target == 0 ? key.PlayerOneAIDifficulty : key.PlayerTwoAIDifficulty;
            IsTargetOpeningSeat = target == key.OpeningPlayerIndex;
            Metrics = new AnalyticsBalanceEffectMetrics(available, c);
        }
    }

    // Separate provenance projection; never add these totals to the primary
    // aggregate. Null card means no source card was recorded, not a guessed card.
    // Triggered wins/losses are from the SOURCE seat's perspective here.
    public sealed class AnalyticsBalanceEffectAttributionSummary
    {
        public int SourcePlayerIndex { get; }
        public int TargetPlayerIndex { get; }
        public string EffectId { get; }
        public string SourceCardId { get; }
        public bool HasSourceCard => SourceCardId != null;
        public string SourceFighterId { get; }
        public string TargetFighterId { get; }
        public string SourceControllerType { get; }
        public string SourceAIDifficulty { get; }
        public bool IsSourceOpeningSeat { get; }
        public AnalyticsBalanceEffectMetrics Metrics { get; }

        internal AnalyticsBalanceEffectAttributionSummary(AnalyticsBalanceCohortKey key, int source,
            int target, string id, string card, int available, AnalyticsEffectBalanceAccumulator.Counters c)
        {
            SourcePlayerIndex = source;
            TargetPlayerIndex = target;
            EffectId = id;
            SourceCardId = card;
            SourceFighterId = source == 0 ? key.PlayerOneFighterId : key.PlayerTwoFighterId;
            TargetFighterId = target == 0 ? key.PlayerOneFighterId : key.PlayerTwoFighterId;
            SourceControllerType = source == 0 ? key.PlayerOneControllerType : key.PlayerTwoControllerType;
            SourceAIDifficulty = source == 0 ? key.PlayerOneAIDifficulty : key.PlayerTwoAIDifficulty;
            IsSourceOpeningSeat = source == key.OpeningPlayerIndex;
            Metrics = new AnalyticsBalanceEffectMetrics(available, c);
        }
    }

    internal sealed class AnalyticsEffectBalanceAccumulator
    {
        internal sealed class Counters
        {
            internal int Observed, AppliedMatches, RefreshedMatches, ActivatedMatches,
                TriggeredMatches, ConsumedMatches, ExpiredMatches, RemovedMatches, Wins, Losses;
            internal long Applied, Refreshed, Triggered, Consumed, Expired, Removed;

            internal void Add(AnalyticsEffectStatistics s, int? winner, int perspective)
            {
                Observed++;
                if (s.TimesApplied > 0) AppliedMatches++;
                if (s.TimesRefreshed > 0) RefreshedMatches++;
                if (s.TimesApplied > 0 || s.TimesRefreshed > 0) ActivatedMatches++;
                if (s.TimesTriggered > 0)
                {
                    TriggeredMatches++;
                    if (winner == perspective) Wins++;
                    else if (winner == 1 - perspective) Losses++;
                }
                if (s.TimesConsumed > 0) ConsumedMatches++;
                if (s.TimesExpired > 0) ExpiredMatches++;
                if (s.TimesRemoved > 0) RemovedMatches++;
                AddTotals(s);
            }

            internal void AddTotals(AnalyticsEffectStatistics s)
            {
                Applied += s.TimesApplied;
                Refreshed += s.TimesRefreshed;
                Triggered += s.TimesTriggered;
                Consumed += s.TimesConsumed;
                Expired += s.TimesExpired;
                Removed += s.TimesRemoved;
            }

            internal bool Matches(AnalyticsEffectStatistics s) =>
                Applied == s.TimesApplied && Refreshed == s.TimesRefreshed &&
                Triggered == s.TimesTriggered && Consumed == s.TimesConsumed &&
                Expired == s.TimesExpired && Removed == s.TimesRemoved;
        }

        private readonly Dictionary<(int target, string id), Counters> effects =
            new Dictionary<(int, string), Counters>();
        private readonly Dictionary<(int source, int target, string id, string card), Counters> attributions =
            new Dictionary<(int, int, string, string), Counters>();

        internal int AvailableMatchCount { get; private set; }
        internal int AttributionSampleCount { get; private set; }
        internal int InconsistentAttributionCount { get; private set; }

        internal void Add(AnalyticsStoredCapture record)
        {
            var capture = record.Capture;
            if (record.Kind != AnalyticsStoredCaptureKind.Completed || capture.HasProcessingFault ||
                capture.EffectStatistics == null) return;

            AvailableMatchCount++;
            int? winner = capture.FinalizedMatch?.WinnerPlayerIndex;
            foreach (var s in capture.EffectStatistics.Records)
                Get(effects, (s.PlayerIndex, s.EffectId)).Add(s, winner, s.PlayerIndex);

            if (capture.EffectAttributions == null) return;
            // Check supplements atomically, once per capture. Historical
            // storage permits a missing supplement or duplicate provenance.
            // A malformed supplement cannot invent source totals or dilute
            // their denominators; primary validated counts remain usable.
            if (!Reconciles(capture.EffectStatistics, capture.EffectAttributions))
            {
                InconsistentAttributionCount++;
                return;
            }

            AttributionSampleCount++;
            foreach (var a in capture.EffectAttributions)
                Get(attributions, (a.SourcePlayerIndex, a.TargetPlayerIndex, a.EffectId, a.SourceCardId))
                    .Add(a.Statistics, winner, a.SourcePlayerIndex);
        }

        private static bool Reconciles(AnalyticsEffectStatisticsCollection primary,
            IReadOnlyList<AnalyticsEffectAttributionStatistics> supplemental)
        {
            var seen = new HashSet<(int source, int target, string id, string card)>();
            var sums = new Dictionary<(int target, string id), Counters>();
            foreach (var a in supplemental)
            {
                if (a == null || a.Statistics == null || a.SourcePlayerIndex < 0 || a.SourcePlayerIndex > 1 ||
                    (a.SourceCardId != null && string.IsNullOrWhiteSpace(a.SourceCardId)) ||
                    !seen.Add((a.SourcePlayerIndex, a.TargetPlayerIndex, a.EffectId, a.SourceCardId)))
                    return false;
                Get(sums, (a.TargetPlayerIndex, a.EffectId)).AddTotals(a.Statistics);
            }

            if (sums.Count != primary.Count) return false;
            foreach (var s in primary.Records)
                if (!sums.TryGetValue((s.PlayerIndex, s.EffectId), out var total) || !total.Matches(s))
                    return false;
            return true;
        }

        private static Counters Get<TKey>(Dictionary<TKey, Counters> map, TKey key)
        {
            if (!map.TryGetValue(key, out var c))
            {
                c = new Counters();
                map.Add(key, c);
            }
            return c;
        }

        internal AnalyticsBalanceEffectSummary[] FreezeEffects(AnalyticsBalanceCohortKey key) =>
            effects.OrderBy(x => x.Key.target).ThenBy(x => x.Key.id, StringComparer.Ordinal)
                .Select(x => new AnalyticsBalanceEffectSummary(key, x.Key.target, x.Key.id,
                    AvailableMatchCount, x.Value)).ToArray();

        internal AnalyticsBalanceEffectAttributionSummary[] FreezeAttributions(AnalyticsBalanceCohortKey key) =>
            attributions.OrderBy(x => x.Key.target).ThenBy(x => x.Key.id, StringComparer.Ordinal)
                .ThenBy(x => x.Key.source).ThenBy(x => x.Key.card, StringComparer.Ordinal)
                .Select(x => new AnalyticsBalanceEffectAttributionSummary(key, x.Key.source, x.Key.target,
                    x.Key.id, x.Key.card, AttributionSampleCount, x.Value)).ToArray();
    }
}
