using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public sealed partial class AnalyticsRecorder
    {
        private AnalyticsParticipantAccumulator participantAccumulator;

        public bool HasInitializedParticipantStatistics => participantAccumulator != null || CaptureClosure?.PlayerOneStatistics != null;

        // Fresh immutable snapshots; an earlier snapshot will never change.
        // Null means collection did not observe a committed match start.
        public AnalyticsParticipantStatistics PlayerOneStatistics =>
            CaptureClosure != null ? CaptureClosure.PlayerOneStatistics : participantAccumulator?.CreateSnapshot(0);

        public AnalyticsParticipantStatistics PlayerTwoStatistics =>
            CaptureClosure != null ? CaptureClosure.PlayerTwoStatistics : participantAccumulator?.CreateSnapshot(1);

        private void InitializeParticipantStatistics(MatchController controller)
        {
            if (participantAccumulator != null || StartInfo == null)
                return;

            participantAccumulator = new AnalyticsParticipantAccumulator(
                StartInfo.PlayerOneStartingDurability, controller.PlayerOne.Energy.AvailableEnergy,
                StartInfo.PlayerTwoStartingDurability, controller.PlayerTwo.Energy.AvailableEnergy);
        }

        private void AccumulateParticipantStatistics(MatchController controller, GameplayEvent entry)
        {
            if (participantAccumulator == null)
                return;

            participantAccumulator.Accumulate(entry);
            if (entry.EventType == GameplayEventType.MatchCompleted ||
                entry.EventType == GameplayEventType.MatchAborted)
            {
                // Terminal event follows committed cleanup. Read only final
                // resource balances; do not manufacture historical deltas.
                participantAccumulator.Seal(
                    controller.PlayerOne.Durability.CurrentDurability,
                    controller.PlayerOne.Energy.AvailableEnergy,
                    controller.PlayerTwo.Durability.CurrentDurability,
                    controller.PlayerTwo.Energy.AvailableEnergy);
            }
        }
    }
}
