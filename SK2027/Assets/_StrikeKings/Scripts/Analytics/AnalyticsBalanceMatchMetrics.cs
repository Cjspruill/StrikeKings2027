using System;
using System.Collections.Generic;
using System.Linq;

namespace StrikeKings.Analytics
{
    // All lengths use authoritative completed terminal observations, even
    // when legacy participant/card statistics are missing. Never mix in
    // aborted matches or truncated prefixes.
    public sealed class AnalyticsBalanceMatchMetrics
    {
        public int CompletedLengthSampleCount { get; }
        public long TotalTurns { get; }
        public long TotalRounds { get; }
        public double? AverageTurns => Mean(TotalTurns, CompletedLengthSampleCount);
        public double? AverageRounds => Mean(TotalRounds, CompletedLengthSampleCount);
        public int WallClockSampleCount { get; }
        public int AdjustedWallClockCount { get; }
        public int MissingWallClockCount => CompletedLengthSampleCount - WallClockSampleCount - AdjustedWallClockCount;
        public double TotalWallClockSeconds { get; }
        public double? AverageWallClockSeconds => Mean(TotalWallClockSeconds, WallClockSampleCount);
        public int ElapsedSampleCount { get; }
        public int MissingElapsedCount => CompletedLengthSampleCount - ElapsedSampleCount;
        public double TotalElapsedSeconds { get; }
        public double? AverageElapsedSeconds => Mean(TotalElapsedSeconds, ElapsedSampleCount);
        // Missing evidence is never treated as zero or inferred from elapsed time.
        public int ActiveDurationSampleCount { get; }
        public double? AverageActiveSeconds => Mean(activeSeconds, ActiveDurationSampleCount);
        private readonly double activeSeconds;

        internal AnalyticsBalanceMatchMetrics(AnalyticsMatchBalanceAccumulator a)
        {
            CompletedLengthSampleCount = a.Completed;
            TotalTurns = a.Turns;
            TotalRounds = a.Rounds;
            WallClockSampleCount = a.WallSamples;
            AdjustedWallClockCount = a.Adjusted;
            TotalWallClockSeconds = a.WallSeconds;
            ElapsedSampleCount = a.ElapsedSamples;
            TotalElapsedSeconds = a.ElapsedSeconds;
            ActiveDurationSampleCount = a.ActiveSamples;
            activeSeconds = a.ActiveSeconds;
        }

        private static double? Mean(double total, int count) => count == 0 ? (double?)null : total / count;
    }

    // Reason strings are category-qualified: a partial closure reason is
    // never a victory or an authoritative abort reason.
    public sealed class AnalyticsBalanceExitReasonSummary
    {
        public string Kind { get; }
        public string Reason { get; }
        public int CaptureCount { get; }

        internal AnalyticsBalanceExitReasonSummary(string kind, string reason, int count)
        { Kind = kind; Reason = reason; CaptureCount = count; }
    }

    internal sealed class AnalyticsMatchBalanceAccumulator
    {
        internal int Completed, WallSamples, Adjusted, ElapsedSamples, ActiveSamples;
        internal long Turns, Rounds;
        internal double WallSeconds, ElapsedSeconds, ActiveSeconds;
        private readonly Dictionary<(string kind, string reason), int> exits =
            new Dictionary<(string kind, string reason), int>();

        internal void Add(AnalyticsStoredCapture record)
        {
            var capture = record.Capture;
            var final = capture.FinalizedMatch;
            string reason;
            switch (record.Kind)
            {
                case AnalyticsStoredCaptureKind.Completed:
                    reason = final.VictoryReason;
                    Completed++;
                    Turns += final.TotalTurns;
                    Rounds += final.TotalRounds;
                    if (final.WasWallClockAdjusted) Adjusted++;
                    else if (final.WallClockDuration.HasValue)
                    {
                        WallSamples++;
                        WallSeconds += final.WallClockDuration.Value.TotalSeconds;
                    }
                    if (final.ElapsedDuration.HasValue)
                    {
                        ElapsedSamples++;
                        ElapsedSeconds += final.ElapsedDuration.Value.TotalSeconds;
                    }
                    if (capture.ActiveGameplayDuration.HasValue)
                    {
                        ActiveSamples++;
                        ActiveSeconds += capture.ActiveGameplayDuration.Value.TotalSeconds;
                    }
                    break;
                case AnalyticsStoredCaptureKind.Aborted:
                    reason = final.AbortReason;
                    break;
                default:
                    reason = capture.Reason.ToString();
                    break;
            }

            var key = (record.Kind.ToString(), reason);
            exits.TryGetValue(key, out int count);
            exits[key] = count + 1;
        }

        internal AnalyticsBalanceExitReasonSummary[] FreezeReasons() =>
            exits.OrderBy(x => x.Key.kind, StringComparer.Ordinal)
                .ThenBy(x => x.Key.reason, StringComparer.Ordinal)
                .Select(x => new AnalyticsBalanceExitReasonSummary(x.Key.kind, x.Key.reason, x.Value))
                .ToArray();
    }
}
