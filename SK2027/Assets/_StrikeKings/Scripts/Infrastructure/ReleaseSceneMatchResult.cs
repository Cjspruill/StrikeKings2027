using System;
using StrikeKings.Core;

namespace StrikeKings.Infrastructure
{
    // Immutable public result; no live player, card, controller or analytics
    // reference survives teardown in this presentation object.
    public sealed class ReleaseSceneMatchResult
    {
        public Guid MatchId { get; }
        public MatchStatus Status { get; }
        public int? WinnerPlayerId { get; }
        public VictoryReason? VictoryReason { get; }
        public int TurnNumber { get; }
        public int RoundNumber { get; }
        public ReleaseSceneParticipantView PlayerOne { get; }
        public ReleaseSceneParticipantView PlayerTwo { get; }

        internal ReleaseSceneMatchResult(MatchController controller,
            ReleaseSceneParticipantView first, ReleaseSceneParticipantView second)
        {
            if (controller.Status != MatchStatus.Completed && controller.Status != MatchStatus.Aborted)
                throw new ArgumentException("Result requires an authoritative terminal match.", nameof(controller));
            MatchId = controller.MatchId;
            Status = controller.Status;
            WinnerPlayerId = Status == MatchStatus.Completed ? controller.Winner?.PlayerId : null;
            VictoryReason = Status == MatchStatus.Completed ? controller.VictoryReason : (VictoryReason?)null;
            TurnNumber = controller.TurnNumber;
            RoundNumber = controller.RoundNumber;
            PlayerOne = first;
            PlayerTwo = second;
        }
    }
}
