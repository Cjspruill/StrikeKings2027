using System;

namespace StrikeKings.Core
{
    public enum TurnClockState
    {
        NotStarted,
        Running,
        Paused,
        Expired,
        Stopped
    }

    [Flags]
    public enum TurnClockPauseReason
    {
        None = 0,
        Reaction = 1,
        PassControl = 2,
        AutomaticResolution = 4
    }

    // Historical information only. Holding a snapshot grants no authority.
    public readonly struct TurnClockSnapshot
    {
        public const double DurationSeconds = 60d;
        public Guid MatchId { get; }
        public int TurnNumber { get; }
        public int? TurnOwnerId { get; }
        public double RemainingSeconds { get; }
        public TurnClockState State { get; }
        public TurnClockPauseReason PauseReasons { get; }
        public double? CapturedAtSeconds { get; }
        public bool HasExpired => TurnNumber > 0 && RemainingSeconds == 0d;

        internal TurnClockSnapshot(Guid matchId, int turnNumber, int? turnOwnerId,
            double remainingSeconds, TurnClockState state,
            TurnClockPauseReason pauseReasons, double? capturedAtSeconds)
        {
            MatchId = matchId;
            TurnNumber = turnNumber;
            TurnOwnerId = turnOwnerId;
            RemainingSeconds = remainingSeconds;
            State = state;
            PauseReasons = pauseReasons;
            CapturedAtSeconds = capturedAtSeconds;
        }
    }

    // Match-owned deterministic clock. The caller supplies trusted monotonic
    // time and authoritative turn identity; there is no Unity/frame dependency.
    internal sealed class AuthoritativeTurnClock
    {
        private const TurnClockPauseReason KnownReasons =
            TurnClockPauseReason.Reaction | TurnClockPauseReason.PassControl |
            TurnClockPauseReason.AutomaticResolution;

        private TurnClockSnapshot snapshot;
        private double segmentStartedAt;
        private double segmentBudget;

        internal TurnClockSnapshot Snapshot => snapshot;

        internal AuthoritativeTurnClock(Guid matchId)
        {
            if (matchId == Guid.Empty)
                throw new ArgumentException("A match identity is required.", nameof(matchId));

            snapshot = new TurnClockSnapshot(matchId, 0, null,
                TurnClockSnapshot.DurationSeconds, TurnClockState.NotStarted,
                TurnClockPauseReason.None, null);
        }

        // A new pause mask takes effect at this observation boundary, not
        // retroactively. Observe before and after authoritative transitions
        // using the same timestamp to avoid charging the wrong state.
        internal bool TryObserve(Guid matchId, int turnNumber, int turnOwnerId,
            double now, TurnClockPauseReason reasons = TurnClockPauseReason.None)
        {
            if (!ValidTime(matchId, now) || turnNumber <= 0 || turnOwnerId < 0 ||
                (reasons & ~KnownReasons) != TurnClockPauseReason.None ||
                snapshot.State == TurnClockState.Stopped)
                return false;

            if (snapshot.TurnNumber == 0 ||
                (snapshot.TurnNumber < int.MaxValue && turnNumber == snapshot.TurnNumber + 1))
            {
                segmentStartedAt = now;
                segmentBudget = TurnClockSnapshot.DurationSeconds;
                Publish(turnNumber, turnOwnerId, segmentBudget, reasons, now);
                return true;
            }

            if (turnNumber != snapshot.TurnNumber || turnOwnerId != snapshot.TurnOwnerId)
                return false;

            double remaining = RemainingAt(now);
            if (remaining > 0d && snapshot.State == TurnClockState.Paused &&
                reasons == TurnClockPauseReason.None)
            {
                segmentStartedAt = now;
                segmentBudget = remaining;
            }

            Publish(turnNumber, turnOwnerId, remaining, reasons, now);
            return true;
        }

        internal bool TryStop(Guid matchId, double now)
        {
            if (!ValidTime(matchId, now))
                return false;
            if (snapshot.State == TurnClockState.Stopped)
                return true;

            snapshot = new TurnClockSnapshot(snapshot.MatchId, snapshot.TurnNumber,
                snapshot.TurnOwnerId, RemainingAt(now), TurnClockState.Stopped,
                TurnClockPauseReason.None, now);
            return true;
        }

        private bool ValidTime(Guid matchId, double now)
        {
            return matchId == snapshot.MatchId && !double.IsNaN(now) &&
                !double.IsInfinity(now) && now >= 0d &&
                (!snapshot.CapturedAtSeconds.HasValue || now >= snapshot.CapturedAtSeconds.Value);
        }

        private double RemainingAt(double now)
        {
            // Compute from the running segment origin, not accumulated
            // frame deltas. Repeated polling does not introduce extra drift.
            return snapshot.State == TurnClockState.Running
                ? Math.Max(0d, segmentBudget - (now - segmentStartedAt))
                : snapshot.RemainingSeconds;
        }

        private void Publish(int turnNumber, int ownerId, double remaining,
            TurnClockPauseReason reasons, double now)
        {
            TurnClockState state;
            if (remaining == 0d)
            {
                state = TurnClockState.Expired;
                reasons = TurnClockPauseReason.None;
            }
            else
            {
                state = reasons == TurnClockPauseReason.None
                    ? TurnClockState.Running : TurnClockState.Paused;
            }
            snapshot = new TurnClockSnapshot(snapshot.MatchId, turnNumber, ownerId,
                remaining, state, reasons, now);
        }
    }
}
