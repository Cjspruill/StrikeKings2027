using System;
using System.Globalization;
using StrikeKings.Core;

namespace StrikeKings.Presentation
{
    public enum TurnClockDisplayTone
    {
        Normal,
        Warning,
        Critical,
        Paused,
        Expired
    }

    // Public, historical, scalar-only projection. Never subtracts elapsed
    // local time, requests a sample, grants authority, or declares timeout.
    public sealed class TurnClockDisplay
    {
        public int DisplaySeconds { get; }
        public string TimeText { get; }
        public string StatusText { get; }
        public TurnClockDisplayTone Tone { get; }

        private TurnClockDisplay(int seconds, string status, TurnClockDisplayTone tone)
        {
            DisplaySeconds = seconds;
            TimeText = (seconds / 60).ToString("D2", CultureInfo.InvariantCulture) + ":" +
                (seconds % 60).ToString("D2", CultureInfo.InvariantCulture);
            StatusText = status;
            Tone = tone;
        }

        // Both the captured presentation frame and the physical progress
        // projection use this same read-only identity filter. External
        // consumers can validate a historical sample without constructing
        // a frame or acquiring any gameplay/interaction authority.
        public static TurnClockSnapshot? FilterForBoard(PresentationBoardSnapshot board,
            TurnClockSnapshot? snapshot)
        {
            if (board == null || board.Status != MatchStatus.Active ||
                !board.ActivePlayerId.HasValue || !snapshot.HasValue)
                return null;

            var clock = snapshot.Value;
            return clock.MatchId == board.MatchId && clock.TurnNumber == board.TurnNumber &&
                clock.TurnOwnerId == board.ActivePlayerId
                ? snapshot : null;
        }

        // No placeholder 60 before enrollment, no timer for a terminal
        // match, and no old turn from a different match/turn generation.
        public static TurnClockDisplay Create(Guid? matchId, int turnNumber,
            MatchStatus status, TurnClockSnapshot? snapshot)
        {
            if (status != MatchStatus.Active || !matchId.HasValue ||
                matchId.Value == Guid.Empty || !snapshot.HasValue || turnNumber <= 0)
                return null;

            var clock = snapshot.Value;
            if (clock.MatchId != matchId.Value || clock.TurnNumber != turnNumber ||
                !clock.TurnOwnerId.HasValue || clock.TurnOwnerId.Value < 0 ||
                double.IsNaN(clock.RemainingSeconds) || double.IsInfinity(clock.RemainingSeconds) ||
                clock.RemainingSeconds < 0d || clock.RemainingSeconds > TurnClockSnapshot.DurationSeconds)
                return null;

            if (clock.State == TurnClockState.Expired)
                return clock.HasExpired
                    ? new TurnClockDisplay(0, "Turn expired", TurnClockDisplayTone.Expired) : null;

            if ((clock.State != TurnClockState.Running && clock.State != TurnClockState.Paused) ||
                clock.RemainingSeconds <= 0d)
                return null;

            // A positive fraction is still usable time. 00:00 is reserved
            // exclusively for the host's authoritative Expired state.
            int seconds = (int)Math.Ceiling(clock.RemainingSeconds);
            if (clock.State == TurnClockState.Paused)
            {
                string label;
                if ((clock.PauseReasons & TurnClockPauseReason.Reaction) != 0)
                    label = "Paused · Reaction";
                else if ((clock.PauseReasons & TurnClockPauseReason.AutomaticResolution) != 0)
                    label = "Paused · Resolving";
                else if ((clock.PauseReasons & TurnClockPauseReason.PassControl) != 0)
                    label = "Paused · Pass control";
                else
                    label = "Paused";
                return new TurnClockDisplay(seconds, label, TurnClockDisplayTone.Paused);
            }

            // Thresholds are presentation-only and do not change the timer.
            var tone = seconds <= 5 ? TurnClockDisplayTone.Critical :
                seconds <= 15 ? TurnClockDisplayTone.Warning : TurnClockDisplayTone.Normal;
            string statusText = tone == TurnClockDisplayTone.Critical ? "Time running out" :
                tone == TurnClockDisplayTone.Warning ? "Low time" : "Turn time";
            return new TurnClockDisplay(seconds, statusText, tone);
        }
    }
}
