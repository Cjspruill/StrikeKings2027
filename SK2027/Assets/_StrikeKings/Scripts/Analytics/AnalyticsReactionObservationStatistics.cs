namespace StrikeKings.Analytics
{
    // Immutable extra evidence not representable by the Phase 11.1 schema.
    // In particular, selection timing is not a fabricated zero-duration sample.
    public sealed class AnalyticsReactionObservationStatistics
    {
        public AnalyticsReactionStatistics Statistics { get; }
        public int PlayerIndex => Statistics.PlayerIndex;
        public int ObservedWindowsOffered { get; }
        public int PendingUnclassifiedWindows => ObservedWindowsOffered - Statistics.WindowsOffered;
        public int DeclinedAfterClaim { get; }
        public int CanceledAfterClaim { get; }
        public int WindowsWithAdditionalSelections { get; }
        public int AdditionalReactionsSubmitted { get; }
        public int AdditionalReactionsResolved { get; }
        public int ClaimDurationSampleCount { get; }
        public double? AverageClaimSeconds { get; }
        public int SelectionDurationSampleCount { get; }
        public double? AverageSelectionSeconds { get; }
        public int PreClaimDeclineDurationSampleCount { get; }
        public double? AveragePreClaimDeclineSeconds { get; }
        public int PostClaimDeclineDurationSampleCount { get; }
        public double? AveragePostClaimDeclineSeconds { get; }
        public int TimeoutDurationSampleCount { get; }
        public double? AverageTimeoutSeconds { get; }

        internal AnalyticsReactionObservationStatistics(AnalyticsReactionStatistics statistics,
            int observed, int lateDeclined, int lateCanceled, int multipleWindows,
            int extraSubmitted, int extraResolved, int samples, double? mean,
            int selectionSamples = 0, double? selectionMean = null,
            int preClaimDeclineSamples = 0, double? preClaimDeclineMean = null,
            int postClaimDeclineSamples = 0, double? postClaimDeclineMean = null,
            int timeoutSamples = 0, double? timeoutMean = null)
        {
            Statistics = statistics;
            ObservedWindowsOffered = observed;
            DeclinedAfterClaim = lateDeclined;
            CanceledAfterClaim = lateCanceled;
            WindowsWithAdditionalSelections = multipleWindows;
            AdditionalReactionsSubmitted = extraSubmitted;
            AdditionalReactionsResolved = extraResolved;
            ClaimDurationSampleCount = samples;
            AverageClaimSeconds = mean;
            SelectionDurationSampleCount = selectionSamples;
            AverageSelectionSeconds = selectionMean;
            PreClaimDeclineDurationSampleCount = preClaimDeclineSamples;
            AveragePreClaimDeclineSeconds = preClaimDeclineMean;
            PostClaimDeclineDurationSampleCount = postClaimDeclineSamples;
            AveragePostClaimDeclineSeconds = postClaimDeclineMean;
            TimeoutDurationSampleCount = timeoutSamples;
            AverageTimeoutSeconds = timeoutMean;
        }
        internal static bool ValidDuration(long samples, long maximum, double? mean) =>
            samples >= 0 && samples <= maximum && mean.HasValue == (samples > 0) &&
            (!mean.HasValue || (mean.Value >= 0d && !double.IsNaN(mean.Value) && !double.IsInfinity(mean.Value)));
    }
}
