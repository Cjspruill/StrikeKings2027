using System;

namespace StrikeKings.Core
{
    internal sealed class ReactionTimer
    {
        private double startedAtSeconds;
        private double lastObservedSeconds;

        public double DurationSeconds { get; }

        public double RemainingSeconds { get; private set; }

        public ReactionTimerState State { get; private set; }

        public bool IsRunning =>
            State == ReactionTimerState.Running;

        public bool IsTerminal =>
            State == ReactionTimerState.Claimed ||
            State == ReactionTimerState.Expired ||
            State == ReactionTimerState.Cancelled;

        internal ReactionTimer(
            double durationSeconds =
                MatchSettings.DefaultReactionClaimDurationSeconds)
        {
            if (double.IsNaN(durationSeconds) ||
                double.IsInfinity(durationSeconds) ||
                durationSeconds <= 0d)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(durationSeconds));
            }

            DurationSeconds = durationSeconds;
            RemainingSeconds = durationSeconds;

            State =
                ReactionTimerState.AwaitingReadiness;
        }

        internal bool TryStart(double nowSeconds)
        {
            if (State != ReactionTimerState.AwaitingReadiness ||
                !IsValidTimestamp(nowSeconds))
            {
                return false;
            }

            startedAtSeconds = nowSeconds;
            lastObservedSeconds = nowSeconds;

            State = ReactionTimerState.Running;

            return true;
        }

        internal bool TryAdvanceTo(double nowSeconds)
        {
            if (!IsRunning ||
                !IsValidTimestamp(nowSeconds) ||
                nowSeconds < lastObservedSeconds)
            {
                return false;
            }

            lastObservedSeconds = nowSeconds;

            double elapsed =
                nowSeconds - startedAtSeconds;

            RemainingSeconds =
                Math.Max(
                    0d,
                    DurationSeconds - elapsed);

            if (RemainingSeconds <= 0d)
            {
                State = ReactionTimerState.Expired;
            }

            return true;
        }

        internal bool TryClaim(double nowSeconds)
        {
            if (!TryAdvanceTo(nowSeconds) ||
                !IsRunning)
            {
                return false;
            }

            State = ReactionTimerState.Claimed;

            return true;
        }

        internal bool TryCancel()
        {
            if (IsTerminal)
            {
                return false;
            }

            State = ReactionTimerState.Cancelled;

            return true;
        }

        private static bool IsValidTimestamp(
            double timestamp)
        {
            return !double.IsNaN(timestamp) &&
                   !double.IsInfinity(timestamp) &&
                   timestamp >= 0d;
        }
    }
}