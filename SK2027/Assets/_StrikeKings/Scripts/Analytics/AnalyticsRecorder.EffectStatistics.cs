using System.Collections.Generic;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public sealed partial class AnalyticsRecorder
    {
        private AnalyticsEffectAccumulator effectAccumulator;

        public bool HasInitializedEffectStatistics => effectAccumulator != null || CaptureClosure?.EffectStatistics != null;

        // Phase 11.1.8: PlayerIndex is the receiving/holding participant.
        // Null before committed startup; empty collection until observed.
        public AnalyticsEffectStatisticsCollection EffectStatistics =>
            CaptureClosure != null ? CaptureClosure.EffectStatistics : effectAccumulator?.CreateSnapshot();

        // Additional, immutable breakdown of the same event counts.
        // Preserves the originating seat and optional source card definition.
        public IReadOnlyList<AnalyticsEffectAttributionStatistics> EffectAttributions =>
            CaptureClosure != null ? CaptureClosure.EffectAttributions : effectAccumulator?.CreateAttributionSnapshot();

        private void InitializeEffectStatistics()
        {
            if (effectAccumulator == null && StartInfo != null)
                effectAccumulator = new AnalyticsEffectAccumulator();
        }

        private void AccumulateEffectStatistics(GameplayEvent entry)
        {
            effectAccumulator?.Accumulate(entry);
        }
    }
}
