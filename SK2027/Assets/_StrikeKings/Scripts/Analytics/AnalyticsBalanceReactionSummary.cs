using System;

namespace StrikeKings.Analytics
{
    // One authorized responder seat in one comparable cohort. Match-level
    // evidence and supplement coverage are separate; no guessed opportunities.
    public sealed class AnalyticsBalanceReactionSummary
    {
        public int PlayerIndex { get; }
        public string FighterId { get; }
        public string ControllerType { get; }
        public string AIDifficulty { get; }
        public bool IsOpeningSeat { get; }
        public int CompletedMatchCount { get; }
        public int StatisticsSampleCount { get; }
        public int MissingStatisticsCount => CompletedMatchCount - StatisticsSampleCount;
        public int ObservationSampleCount { get; }
        public int InconsistentObservationCount { get; }
        public int MissingObservationCount => CompletedMatchCount - ObservationSampleCount - InconsistentObservationCount;
        public int MatchesWithClassifiedWindows { get; }
        public int MatchesWithClaims { get; }
        public int MatchesWithSubmissions { get; }

        // Original contract: offered == claimed + declined + timed out + canceled.
        // These are first dispositions, not necessarily all observed offers.
        public long WindowsOffered { get; }
        public long WindowsClaimed { get; }
        public long WindowsDeclined { get; }
        public long WindowsTimedOut { get; }
        public long WindowsCanceled { get; }
        public long ReactionsSubmitted { get; }
        public long ReactionsResolved { get; }
        public long ClaimRateDenominator => WindowsOffered;
        public long ResolutionRateDenominator => ReactionsSubmitted;
        public double? ClaimRate => Divide(WindowsClaimed, WindowsOffered);
        public double? DeclineRate => Divide(WindowsDeclined, WindowsOffered);
        public double? TimeoutRate => Divide(WindowsTimedOut, WindowsOffered);
        public double? CancellationRate => Divide(WindowsCanceled, WindowsOffered);
        // Finalization is not proof that the underlying card/effect succeeded.
        public double? ReactionResolutionRate => Divide(ReactionsResolved, ReactionsSubmitted);
        public double? ReactionsSubmittedPerClaim => Divide(ReactionsSubmitted, WindowsClaimed);
        public double? AverageClassifiedWindowsPerMatch => Divide(WindowsOffered, StatisticsSampleCount);
        public double? AverageClaimsPerMatch => Divide(WindowsClaimed, StatisticsSampleCount);
        public double? AverageSubmissionsPerMatch => Divide(ReactionsSubmitted, StatisticsSampleCount);

        // Supplement metrics only use primary rows with matching observations.
        public long ObservedWindowsOffered { get; }
        public long ObservedClassifiedWindows { get; }
        public long PendingUnclassifiedWindows => ObservedWindowsOffered - ObservedClassifiedWindows;
        public long ObservedWindowsClaimed { get; }
        public long ObservedReactionsSubmitted { get; }
        public long ObservedReactionsResolved { get; }
        public long DeclinedAfterClaim { get; }
        public long CanceledAfterClaim { get; }
        public long WindowsWithAdditionalSelections { get; }
        public long AdditionalReactionsSubmitted { get; }
        public long AdditionalReactionsResolved { get; }
        public double? ObservedClaimRate => Divide(ObservedWindowsClaimed, ObservedWindowsOffered);
        public double? ClassificationRate => Divide(ObservedClassifiedWindows, ObservedWindowsOffered);
        public double? PostClaimDeclineRate => Divide(DeclinedAfterClaim, ObservedWindowsClaimed);
        public double? PostClaimCancellationRate => Divide(CanceledAfterClaim, ObservedWindowsClaimed);
        public double? AdditionalSelectionWindowRate => Divide(WindowsWithAdditionalSelections, ObservedWindowsClaimed);
        public double? AdditionalReactionResolutionRate => Divide(AdditionalReactionsResolved, AdditionalReactionsSubmitted);
        public long ClaimDurationSampleCount { get; }
        public double? AverageClaimSeconds { get; }
        public double? ClaimTimingCoverage => Divide(ClaimDurationSampleCount, ObservedWindowsClaimed);
        public long SelectionDurationSampleCount { get; }
        public double? AverageSelectionSeconds { get; }
        public long PreClaimDeclineDurationSampleCount { get; }
        public double? AveragePreClaimDeclineSeconds { get; }
        public long PostClaimDeclineDurationSampleCount { get; }
        public double? AveragePostClaimDeclineSeconds { get; }
        public long TimeoutDurationSampleCount { get; }
        public double? AverageTimeoutSeconds { get; }

        internal AnalyticsBalanceReactionSummary(AnalyticsBalanceCohortKey key, int seat,
            int completed, AnalyticsReactionBalanceAccumulator.Counters c)
        {
            PlayerIndex = seat;
            FighterId = seat == 0 ? key.PlayerOneFighterId : key.PlayerTwoFighterId;
            ControllerType = seat == 0 ? key.PlayerOneControllerType : key.PlayerTwoControllerType;
            AIDifficulty = seat == 0 ? key.PlayerOneAIDifficulty : key.PlayerTwoAIDifficulty;
            IsOpeningSeat = seat == key.OpeningPlayerIndex;
            CompletedMatchCount = completed;
            StatisticsSampleCount = c.PrimarySamples;
            ObservationSampleCount = c.ObservationSamples;
            InconsistentObservationCount = c.Inconsistent;
            MatchesWithClassifiedWindows = c.WindowMatches;
            MatchesWithClaims = c.ClaimMatches;
            MatchesWithSubmissions = c.SubmissionMatches;
            WindowsOffered = c.Offered;
            WindowsClaimed = c.Claimed;
            WindowsDeclined = c.Declined;
            WindowsTimedOut = c.TimedOut;
            WindowsCanceled = c.Canceled;
            ReactionsSubmitted = c.Submitted;
            ReactionsResolved = c.Resolved;
            ObservedWindowsOffered = c.ObservedOffered;
            ObservedClassifiedWindows = c.ObservedClassified;
            ObservedWindowsClaimed = c.ObservedClaimed;
            ObservedReactionsSubmitted = c.ObservedSubmitted;
            ObservedReactionsResolved = c.ObservedResolved;
            DeclinedAfterClaim = c.LateDeclined;
            CanceledAfterClaim = c.LateCanceled;
            WindowsWithAdditionalSelections = c.MultipleWindows;
            AdditionalReactionsSubmitted = c.ExtraSubmitted;
            AdditionalReactionsResolved = c.ExtraResolved;
            ClaimDurationSampleCount = c.TimingSamples;
            AverageClaimSeconds = c.TimingSamples == 0 ? (double?)null : c.TimingMean;
            SelectionDurationSampleCount = c.SelectionSamples;
            AverageSelectionSeconds = c.SelectionSamples == 0 ? (double?)null : c.SelectionMean;
            PreClaimDeclineDurationSampleCount = c.PreClaimDeclineSamples;
            AveragePreClaimDeclineSeconds = c.PreClaimDeclineSamples == 0 ? (double?)null : c.PreClaimDeclineMean;
            PostClaimDeclineDurationSampleCount = c.PostClaimDeclineSamples;
            AveragePostClaimDeclineSeconds = c.PostClaimDeclineSamples == 0 ? (double?)null : c.PostClaimDeclineMean;
            TimeoutDurationSampleCount = c.TimeoutSamples;
            AverageTimeoutSeconds = c.TimeoutSamples == 0 ? (double?)null : c.TimeoutMean;
        }

        private static double? Divide(long numerator, long denominator) =>
            denominator == 0 ? (double?)null : (double)numerator / denominator;
    }

    internal sealed class AnalyticsReactionBalanceAccumulator
    {
        internal sealed class Counters
        {
            internal int PrimarySamples, ObservationSamples, Inconsistent, WindowMatches, ClaimMatches, SubmissionMatches;
            internal long Offered, Claimed, Declined, TimedOut, Canceled, Submitted, Resolved;
            internal long ObservedOffered, ObservedClassified, ObservedClaimed, ObservedSubmitted, ObservedResolved;
            internal long LateDeclined, LateCanceled, MultipleWindows, ExtraSubmitted, ExtraResolved, TimingSamples;
            internal double TimingMean;
            internal long SelectionSamples;
            internal double SelectionMean;
            internal long PreClaimDeclineSamples;
            internal double PreClaimDeclineMean;
            internal long PostClaimDeclineSamples;
            internal double PostClaimDeclineMean;
            internal long TimeoutSamples;
            internal double TimeoutMean;

            internal void Add(AnalyticsReactionStatistics s)
            {
                PrimarySamples++;
                if (s.WindowsOffered > 0) WindowMatches++;
                if (s.WindowsClaimed > 0) ClaimMatches++;
                if (s.ReactionsSubmitted > 0) SubmissionMatches++;
                Offered += s.WindowsOffered;
                Claimed += s.WindowsClaimed;
                Declined += s.WindowsDeclined;
                TimedOut += s.WindowsTimedOut;
                Canceled += s.WindowsCanceled;
                Submitted += s.ReactionsSubmitted;
                Resolved += s.ReactionsResolved;
            }

            private static void Merge(int count, double? mean, ref long samples, ref double average)
            {
                if (count <= 0 || !mean.HasValue) return;
                samples += count;
                average += (mean.Value - average) * ((double)count / samples);
            }

            internal void Add(AnalyticsReactionObservationStatistics o)
            {
                ObservationSamples++;
                var s = o.Statistics;
                ObservedOffered += o.ObservedWindowsOffered;
                ObservedClassified += s.WindowsOffered;
                ObservedClaimed += s.WindowsClaimed;
                ObservedSubmitted += s.ReactionsSubmitted;
                ObservedResolved += s.ReactionsResolved;
                LateDeclined += o.DeclinedAfterClaim;
                LateCanceled += o.CanceledAfterClaim;
                MultipleWindows += o.WindowsWithAdditionalSelections;
                ExtraSubmitted += o.AdditionalReactionsSubmitted;
                ExtraResolved += o.AdditionalReactionsResolved;
                if (o.ClaimDurationSampleCount > 0)
                {
                    // Sample-weighted online mean avoids an overflow-prone
                    // mean * count sum and never substitutes zero for absent timing.
                    TimingSamples += o.ClaimDurationSampleCount;
                    TimingMean += (o.AverageClaimSeconds.Value - TimingMean) *
                        ((double)o.ClaimDurationSampleCount / TimingSamples);
                }
                Merge(o.SelectionDurationSampleCount, o.AverageSelectionSeconds, ref SelectionSamples, ref SelectionMean);
                Merge(o.PreClaimDeclineDurationSampleCount, o.AveragePreClaimDeclineSeconds, ref PreClaimDeclineSamples, ref PreClaimDeclineMean);
                Merge(o.PostClaimDeclineDurationSampleCount, o.AveragePostClaimDeclineSeconds, ref PostClaimDeclineSamples, ref PostClaimDeclineMean);
                Merge(o.TimeoutDurationSampleCount, o.AverageTimeoutSeconds, ref TimeoutSamples, ref TimeoutMean);
            }
        }

        private readonly Counters[] seats = { new Counters(), new Counters() };

        internal void Add(AnalyticsStoredCapture record)
        {
            var capture = record.Capture;
            if (record.Kind != AnalyticsStoredCaptureKind.Completed || capture.HasProcessingFault ||
                capture.ReactionStatistics == null) return;
            foreach (var s in capture.ReactionStatistics.Records)
            {
                var c = seats[s.PlayerIndex];
                c.Add(s);
                if (capture.ReactionObservations == null) continue;
                AnalyticsReactionObservationStatistics found = null;
                bool duplicate = false;
                foreach (var o in capture.ReactionObservations)
                {
                    if (o == null || o.Statistics == null || o.PlayerIndex != s.PlayerIndex) continue;
                    if (found != null) { duplicate = true; break; }
                    found = o;
                }
                if (duplicate || (found != null && !Reconciles(s, found)))
                    c.Inconsistent++;
                else if (found != null)
                    c.Add(found);
            }
        }

        private static bool Reconciles(AnalyticsReactionStatistics s, AnalyticsReactionObservationStatistics o)
        {
            var r = o.Statistics;
            if (s.PlayerIndex != r.PlayerIndex || s.WindowsOffered != r.WindowsOffered ||
                s.WindowsClaimed != r.WindowsClaimed || s.WindowsDeclined != r.WindowsDeclined ||
                s.WindowsTimedOut != r.WindowsTimedOut || s.WindowsCanceled != r.WindowsCanceled ||
                s.ReactionsSubmitted != r.ReactionsSubmitted || s.ReactionsResolved != r.ReactionsResolved)
                return false;

            // Bounds from the committed window/selection state machine.
            // Late dispositions are distinct from first dispositions;
            // additional submissions/resolutions are a subset of selections.
            long firstSubmitted = (long)s.ReactionsSubmitted - o.AdditionalReactionsSubmitted;
            long firstResolved = (long)s.ReactionsResolved - o.AdditionalReactionsResolved;
            return o.ObservedWindowsOffered >= s.WindowsOffered &&
                o.DeclinedAfterClaim >= 0 && o.CanceledAfterClaim >= 0 &&
                (long)o.DeclinedAfterClaim + o.CanceledAfterClaim <= s.WindowsClaimed &&
                o.WindowsWithAdditionalSelections >= 0 &&
                o.AdditionalReactionsSubmitted == o.WindowsWithAdditionalSelections &&
                o.AdditionalReactionsResolved >= 0 && o.AdditionalReactionsResolved <= o.AdditionalReactionsSubmitted &&
                firstSubmitted >= o.WindowsWithAdditionalSelections && firstSubmitted <= s.WindowsClaimed &&
                firstResolved >= o.WindowsWithAdditionalSelections && firstResolved <= firstSubmitted &&
                AnalyticsReactionObservationStatistics.ValidDuration(o.SelectionDurationSampleCount, s.ReactionsSubmitted, o.AverageSelectionSeconds) &&
                AnalyticsReactionObservationStatistics.ValidDuration(o.PreClaimDeclineDurationSampleCount, s.WindowsDeclined, o.AveragePreClaimDeclineSeconds) &&
                AnalyticsReactionObservationStatistics.ValidDuration(o.PostClaimDeclineDurationSampleCount, o.DeclinedAfterClaim, o.AveragePostClaimDeclineSeconds) &&
                AnalyticsReactionObservationStatistics.ValidDuration(o.TimeoutDurationSampleCount, s.WindowsTimedOut, o.AverageTimeoutSeconds) &&
                o.ClaimDurationSampleCount >= 0 && o.ClaimDurationSampleCount <= s.WindowsClaimed &&
                o.AverageClaimSeconds.HasValue == (o.ClaimDurationSampleCount > 0) &&
                (!o.AverageClaimSeconds.HasValue || (!double.IsNaN(o.AverageClaimSeconds.Value) &&
                    !double.IsInfinity(o.AverageClaimSeconds.Value) && o.AverageClaimSeconds.Value >= 0d));
        }

        internal AnalyticsBalanceReactionSummary[] Freeze(AnalyticsBalanceCohortKey key, int completed) =>
            new[] { new AnalyticsBalanceReactionSummary(key, 0, completed, seats[0]),
                new AnalyticsBalanceReactionSummary(key, 1, completed, seats[1]) };
    }
}
