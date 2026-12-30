namespace StrikeKings.Analytics
{
    // Immutable grouped provenance. The established statistics schema stays
    // unchanged and its PlayerIndex continues to mean the affected seat.
    public sealed class AnalyticsEffectAttributionStatistics
    {
        public int SourcePlayerIndex { get; }
        public int TargetPlayerIndex => Statistics.PlayerIndex;
        public string EffectId => Statistics.EffectId;
        public string SourceCardId { get; }
        public bool HasSourceCard => SourceCardId != null;
        public AnalyticsEffectStatistics Statistics { get; }

        internal AnalyticsEffectAttributionStatistics(int sourcePlayerIndex,
            string sourceCardId, AnalyticsEffectStatistics statistics)
        {
            SourcePlayerIndex = sourcePlayerIndex;
            SourceCardId = sourceCardId;
            Statistics = statistics;
        }
    }
}
