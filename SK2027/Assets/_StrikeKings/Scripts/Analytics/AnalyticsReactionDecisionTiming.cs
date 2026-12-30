using System;

namespace StrikeKings.Analytics
{
    // Immutable scalar evidence; an absent field is not a zero-duration sample.
    internal readonly struct AnalyticsReactionTimingEvidence
    {
        internal double? SelectionElapsedSeconds { get; }
        internal double? PreClaimDeclineElapsedSeconds { get; }
        internal double? PostClaimDeclineElapsedSeconds { get; }
        internal double? TimeoutElapsedSeconds { get; }

        internal AnalyticsReactionTimingEvidence(double? selection = null, double? preClaimDecline = null,
            double? postClaimDecline = null, double? timeout = null)
        {
            SelectionElapsedSeconds = selection;
            PreClaimDeclineElapsedSeconds = preClaimDecline;
            PostClaimDeclineElapsedSeconds = postClaimDecline;
            TimeoutElapsedSeconds = timeout;
        }
    }

    // Tracks the authorized claimed decision, not the whole window or
    // resolution. A rolled-back uncommitted choice resumes the same
    // sample; successful submission consumes it, and Greg starts another.
    internal sealed class AnalyticsReactionDecisionTiming
    {
        private readonly long frequency;
        private long windowId, last, start, accumulated;
        private bool waiting, stopped, invalid;

        internal AnalyticsReactionDecisionTiming(long frequency)
        {
            if (frequency <= 0) throw new ArgumentOutOfRangeException(nameof(frequency));
            this.frequency = frequency;
        }

        internal void Transition(long id, bool paused, long now)
        {
            if (id <= 0 || now < 0) { Clear(); return; }
            if (id != windowId)
            {
                Clear();
                if (!paused) return;
                windowId = id;
                last = now;
            }
            if (now < last) { invalid = true; return; }
            last = now;
            if (invalid) return;
            if (paused)
            {
                if (waiting) return;
                waiting = true;
                stopped = false;
                start = now;
            }
            else if (waiting)
            {
                accumulated += now - start;
                waiting = false;
                stopped = true;
            }
        }

        internal double? Take(long id)
        {
            if (id != windowId || id <= 0) return null;
            double? value = !invalid && stopped && !waiting ?
                (double)accumulated / frequency : (double?)null;
            Clear();
            return value;
        }

        private void Clear()
        {
            windowId = last = start = accumulated = 0;
            waiting = stopped = invalid = false;
        }
    }
}
