using System;
using System.Diagnostics;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public sealed partial class AnalyticsRecorder
    {
        private int captureSeed;
        private int lastObservedTurn;
        private int lastObservedRound;
        private long lastFullyProcessedSequence;
        private bool captureProcessingFault;

        public AnalyticsCaptureClosure CaptureClosure { get; private set; }
        public bool IsCaptureClosed => CaptureClosure != null;
        public bool HasCaptureProcessingFault => captureProcessingFault;

        // Main-thread host cleanup after a terminal event, controller loss,
        // or detection of an interrupted event stream. Does not stop a healthy
        // live capture and must never change the observer registry in delivery.
        public bool TryCleanupCapture()
        {
            if (subscription == null || GameplayObserverMutationGuard.IsActive)
                return false;
            if (!subscription.TryGetTarget(out MatchController controller) || controller.IsDisposed)
                return TryReleaseSubscription(AnalyticsCaptureCloseReason.ControllerUnavailable);
            if (CaptureClosure != null || HasTerminalEvent || captureProcessingFault)
                return TryReleaseSubscription(AnalyticsCaptureCloseReason.TerminalFinalizationUnavailable);
            if (controller.GameplayEventCount > AcceptedEventCount)
                return TryReleaseSubscription(AnalyticsCaptureCloseReason.InterruptedEventStream);
            return false;
        }

        private bool TryReleaseSubscription(AnalyticsCaptureCloseReason requestedReason)
        {
            if (subscription == null || GameplayObserverMutationGuard.IsActive)
                return false;

            bool controllerAvailable = subscription.TryGetTarget(out MatchController controller) &&
                !controller.IsDisposed;
            var reason = !controllerAvailable ? AnalyticsCaptureCloseReason.ControllerUnavailable :
                controller.GameplayEventCount > AcceptedEventCount ? AnalyticsCaptureCloseReason.InterruptedEventStream :
                requestedReason;

            // Freeze first. If an earlier observer/contract fault makes this
            // fail, keep the registration handle for a safe explicit retry.
            FreezeCapture(reason);
            if (controllerAvailable)
            {
                // A false result outside the notification guard means the
                // trusted host already removed the observer. No retry needed.
                controller.UnregisterGameplayObserver(this);
                UnregisterDevelopmentOpeningEvidence(controller);
                controller.UnregisterDecisionPauseObserver(ObserveDecisionPause);
            }
            subscription = null;
            // Without actual host enrollment provisional opening evidence
            // cannot be exported or kept after the subscription ends.
            if (Metadata?.IsAutomatedPlaytest != true)
                ClearDevelopmentCardTrace();
            return true;
        }

        private void FreezeCapture(AnalyticsCaptureCloseReason requestedReason)
        {
            if (CaptureClosure != null || sequence == null)
                return;

            var terminal = FinalizedMatch;
            var reason = terminal != null ? (terminal.IsCompleted ? AnalyticsCaptureCloseReason.Completed :
                AnalyticsCaptureCloseReason.Aborted) : captureProcessingFault ? AnalyticsCaptureCloseReason.ProcessingFault : HasTerminalEvent ?
                AnalyticsCaptureCloseReason.TerminalFinalizationUnavailable : requestedReason;
            DateTimeOffset closedAt = terminal != null ? terminal.ObservedEndedAtUtc : DateTimeOffset.UtcNow;
            TimeSpan? elapsed = terminal?.ElapsedDuration;
            if (terminal == null && elapsedOrigin.HasValue)
            {
                double seconds = Math.Max(0d, ((double)Stopwatch.GetTimestamp() -
                    elapsedOrigin.Value) / Stopwatch.Frequency);
                elapsed = TimeSpan.FromSeconds(seconds);
            }

            // Terminal snapshots are reused, while an interrupted capture is
            // frozen from the observed counters only. Never read later resource
            // balances or synthesize pending window/attack/effect dispositions.
            var frozen = new AnalyticsCaptureClosure(sequence.MatchId, captureSeed, reason,
                LastSequenceNumber, lastFullyProcessedSequence, captureProcessingFault,
                lastObservedTurn, lastObservedRound, HasStarted,
                HasTerminalEvent, closedAt, elapsed, StartInfo, Metadata, terminal,
                terminal != null ? terminal.PlayerOneStatistics : PlayerOneStatistics,
                terminal != null ? terminal.PlayerTwoStatistics : PlayerTwoStatistics,
                terminal != null ? terminal.CardStatistics : CardStatistics,
                terminal != null ? terminal.EffectStatistics : EffectStatistics,
                terminal != null ? terminal.EffectAttributions : EffectAttributions,
                terminal != null ? terminal.ReactionStatistics : ReactionStatistics,
                terminal != null ? terminal.ReactionObservations : ReactionObservations,
                terminal != null ? terminal.EventTally : EventTally, FreezeTimeline(),
                FreezeActiveGameplayDuration(terminal, elapsed));

            // Publish only after successful snapshot construction. Drop every
            // mutable accumulator, including its transient identity maps and
            // redundant counters; existing snapshot accessors read the closure.
            CaptureClosure = frozen;
            participantAccumulator = null;
            cardAccumulator = null;
            effectAccumulator = null;
            reactionAccumulator = null;
            elapsedOrigin = null;
            activeTime = null;
            reactionDecisionTiming = null;
            elapsedTerminalTimestamp = null;
            eventTallyAccumulator = null;
            timelineRows = null;
        }
    }
}
