using System;
using System.Diagnostics;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // Two independently overlapping suspension reasons. Only their union
    // is subtracted. Invalid/non-monotonic clock evidence fails closed.
    internal sealed class AnalyticsActiveTimeAccumulator
    {
        private readonly long frequency;
        private long origin, previous;
        private long inactiveTicks;
        private bool started, invalid, decisionPaused, sessionSuspended;

        internal AnalyticsActiveTimeAccumulator(long frequency)
        {
            if (frequency <= 0) throw new ArgumentOutOfRangeException(nameof(frequency));
            this.frequency = frequency;
        }

        internal void Start(long timestamp)
        {
            if (started || timestamp < 0) { invalid = true; return; }
            origin = previous = timestamp;
            started = true;
        }

        private bool Advance(long timestamp)
        {
            if (!started || invalid || timestamp < previous)
            { invalid = true; return false; }
            if (decisionPaused || sessionSuspended)
                inactiveTicks += timestamp - previous;
            previous = timestamp;
            return true;
        }

        internal bool SetDecisionPause(long timestamp, bool paused)
        {
            if (!Advance(timestamp)) return false;
            decisionPaused = paused;
            return true;
        }

        internal bool SetSessionSuspended(long timestamp, bool suspended)
        {
            if (!Advance(timestamp)) return false;
            sessionSuspended = suspended;
            return true;
        }

        internal TimeSpan? Finish(long timestamp)
        {
            if (!Advance(timestamp)) return null;
            try { return TimeSpan.FromSeconds((double)(timestamp - origin - inactiveTicks) / frequency); }
            catch (OverflowException) { return null; }
        }
    }

    public sealed partial class AnalyticsRecorder
    {
        private AnalyticsActiveTimeAccumulator activeTime;

        // Trusted local session host opts in BEFORE match initialization
        // and must explicitly signal external suspension/resume. The clock
        // is the same monotonic Stopwatch source as observed elapsed time.
        // Legacy and synthetic batch hosts remain unknown unless integrated.
        public bool TryEnableActiveGameplayTiming(MatchController controller)
        {
            if (disposed || !Settings.CollectionEnabled || activeTime != null ||
                GameplayObserverMutationGuard.IsActive || CaptureClosure != null ||
                controller == null || subscription == null ||
                !subscription.TryGetTarget(out var bound) || !ReferenceEquals(controller, bound) ||
                controller.IsDisposed || controller.Status != MatchStatus.NotStarted ||
                controller.GameplayEventCount != 0 ||
                !controller.RegisterDecisionPauseObserver(ObserveDecisionPause))
                return false;
            activeTime = new AnalyticsActiveTimeAccumulator(Stopwatch.Frequency);
            reactionDecisionTiming = new AnalyticsReactionDecisionTiming(Stopwatch.Frequency);
            return true;
        }

        // Suspension signal from the same trusted host, outside publication.
        // This is observational; it neither pauses the rules nor stops a timer.
        public bool TrySetGameplaySessionSuspended(MatchController controller, bool suspended)
        {
            if (disposed || activeTime == null || CaptureClosure != null ||
                GameplayObserverMutationGuard.IsActive || !HasStarted ||
                controller == null || subscription == null ||
                !subscription.TryGetTarget(out var bound) || !ReferenceEquals(controller, bound) ||
                !controller.IsActive)
                return false;
            return activeTime.SetSessionSuspended(Stopwatch.GetTimestamp(), suspended);
        }

        private void ObserveDecisionPause(bool paused)
        {
            if (!disposed && CaptureClosure == null && activeTime != null && HasStarted)
            {
                long now = Stopwatch.GetTimestamp();
                activeTime.SetDecisionPause(now, paused);
                if (subscription != null && subscription.TryGetTarget(out var c) &&
                    c.Reactions?.CurrentWindowId is int windowId)
                    reactionDecisionTiming?.Transition(windowId, paused, now);
            }
        }

        private TimeSpan? FreezeActiveGameplayDuration(AnalyticsFinalizedMatch terminal, TimeSpan? elapsed)
        {
            // Interrupted or detached streams do not evidence a complete
            // duration. A real aborted terminal can still supply evidence.
            if (terminal == null || activeTime == null ||
                !elapsedTerminalTimestamp.HasValue || !elapsed.HasValue)
                return null;
            var duration = activeTime.Finish(elapsedTerminalTimestamp.Value);
            return duration.HasValue && duration.Value >= TimeSpan.Zero &&
                duration.Value <= elapsed.Value ? duration : null;
        }
    }
}
