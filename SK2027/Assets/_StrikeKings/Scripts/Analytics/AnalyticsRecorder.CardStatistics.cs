using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public sealed partial class AnalyticsRecorder
    {
        private AnalyticsCardAccumulator cardAccumulator;

        public bool HasInitializedCardStatistics => cardAccumulator != null || CaptureClosure?.CardStatistics != null;

        // Fresh immutable collection of observed (participant, card definition)
        // records. Null before committed startup; no hidden hand or catalog census.
        public AnalyticsCardStatisticsCollection CardStatistics =>
            CaptureClosure != null ? CaptureClosure.CardStatistics : cardAccumulator?.CreateSnapshot();

        private void InitializeCardStatistics()
        {
            if (cardAccumulator == null && StartInfo != null)
                cardAccumulator = new AnalyticsCardAccumulator();
        }

        private void AccumulateCardStatistics(MatchController controller, GameplayEvent entry)
        {
            if (cardAccumulator == null)
                return;

            // NowOrNever's generic resource transaction has no card identity.
            // At synchronous delivery, its active commitment can prove the
            // executing card identity, including a paid execution that aborts.
            // Do not infer a card from unrelated energy spending.
            long? executingCardId = null;
            if (entry.EventType == GameplayEventType.EnergySpent &&
                entry.SourcePlayerIndex.HasValue)
            {
                var commitment = controller.NowOrNeverCommitments.ActiveCommitment;
                if (commitment != null &&
                    commitment.State == NowOrNeverExecutionState.Executing &&
                    !commitment.ExecutionCostTransaction.HasValue &&
                    commitment.TurnNumber == entry.TurnNumber &&
                    commitment.RoundNumber == entry.RoundNumber &&
                    controller.NowOrNeverCommitments.OwnsCurrentCommitment(commitment))
                {
                    var owner = entry.SourcePlayerIndex.Value == 0 ?
                        controller.PlayerOne : controller.PlayerTwo;
                    if (entry.SourcePlayerIndex.Value >= 0 &&
                        entry.SourcePlayerIndex.Value <= 1 &&
                        owner.PlayerId == commitment.PlayerId)
                        executingCardId = commitment.CardInstanceId;
                }
            }

            cardAccumulator.Accumulate(entry, executingCardId);
        }
    }
}
