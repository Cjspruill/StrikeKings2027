using System;
using System.Collections.Generic;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public sealed partial class AnalyticsRecorder
    {
        private AnalyticsReactionAccumulator reactionAccumulator;
        private AnalyticsReactionDecisionTiming reactionDecisionTiming;

        public bool HasInitializedReactionStatistics => reactionAccumulator != null || CaptureClosure?.ReactionStatistics != null;

        // The original Phase 11.1.8 schema requires classified offers =
        // claimed + declined + timed out + canceled. Pending offers are
        // represented separately in ReactionObservations.
        public AnalyticsReactionStatisticsCollection ReactionStatistics =>
            CaptureClosure != null ? CaptureClosure.ReactionStatistics : reactionAccumulator?.CreateSnapshot();

        public IReadOnlyList<AnalyticsReactionObservationStatistics> ReactionObservations =>
            CaptureClosure != null ? CaptureClosure.ReactionObservations : reactionAccumulator?.CreateObservationSnapshot();

        private void InitializeReactionStatistics()
        {
            if (reactionAccumulator == null && StartInfo != null)
                reactionAccumulator = new AnalyticsReactionAccumulator();
        }

        private void AccumulateReactionStatistics(MatchController controller, GameplayEvent entry)
        {
            if (reactionAccumulator == null)
                return;

            double? elapsedClaimSeconds = null;
            double? selection = null, preDecline = null, postDecline = null, timeout = null;
            var manager = controller.Reactions;
            if (entry.Payload is ReactionWindowGameplayEventPayload payload &&
                manager?.CurrentWindowId is int windowId && windowId == payload.ReactionWindowId)
            {
                // Read the genuine readiness-based timer, not wall time
                // since offer publication. Closing preserves remaining time.
                double duration = controller.Settings.ReactionClaimDurationSeconds;
                double? remaining = manager.RemainingClaimSeconds;
                bool validTimer = remaining.HasValue && duration > 0d &&
                    !double.IsInfinity(duration) && !double.IsNaN(remaining.Value) &&
                    !double.IsInfinity(remaining.Value) && remaining.Value >= 0d && remaining.Value <= duration;
                if (entry.EventType == GameplayEventType.ReactionWindowClaimed &&
                    manager.CurrentState == ReactionWindowState.Claimed && validTimer && remaining.Value > 0d)
                    elapsedClaimSeconds = duration - remaining.Value;
                else if (entry.EventType == GameplayEventType.ReactionWindowDeclined &&
                    manager.CurrentState == ReactionWindowState.Closed)
                {
                    if (manager.CurrentWasClaimed == true)
                        postDecline = reactionDecisionTiming?.Take(windowId);
                    else if (manager.CurrentWasClaimed == false && validTimer && remaining.Value > 0d)
                        preDecline = duration - remaining.Value;
                }
                else if (entry.EventType == GameplayEventType.ReactionWindowTimedOut &&
                    manager.CurrentState == ReactionWindowState.Closed && validTimer && remaining.Value == 0d)
                    timeout = duration;
                else if (entry.EventType == GameplayEventType.ReactionWindowCanceled)
                    reactionDecisionTiming?.Take(windowId); // Cancellation is not selection or decline.
            }
            else if (entry.EventType == GameplayEventType.ReactionSubmitted &&
                entry.Payload is ReactionGameplayEventPayload submitted &&
                manager?.CurrentWindowId is int selectedWindowId && selectedWindowId == submitted.ReactionWindowId &&
                manager.CurrentState == ReactionWindowState.Resolving)
                selection = reactionDecisionTiming?.Take(selectedWindowId);

            var timing = new AnalyticsReactionTimingEvidence(selection, preDecline, postDecline, timeout);
            reactionAccumulator.Accumulate(entry, elapsedClaimSeconds, timing);
            ObserveTimelineReactionTiming(entry, elapsedClaimSeconds, timing);
        }
    }
}
