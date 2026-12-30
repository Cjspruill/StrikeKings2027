using System;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // DA01: accept a contiguous prefix of one authoritative match stream.
    // This deliberately retains no GameplayEvent, payload or live match state.
    internal sealed class AnalyticsEventSequence
    {
        internal Guid MatchId { get; }
        internal long LastSequenceNumber { get; private set; }
        internal long AcceptedEventCount => LastSequenceNumber;
        internal bool HasStarted { get; private set; }
        internal bool HasTerminalEvent { get; private set; }

        internal AnalyticsEventSequence(Guid matchId)
        {
            if (matchId == Guid.Empty)
                throw new ArgumentException("Match identity must not be empty.", nameof(matchId));
            MatchId = matchId;
        }

        internal bool TryAccept(GameplayEvent entry)
        {
            // Subtract from the positive incoming sequence instead of
            // incrementing the cursor, avoiding a long overflow at its limit.
            if (ReferenceEquals(entry, null) || HasTerminalEvent ||
                entry.MatchId != MatchId || entry.SequenceNumber <= 0 ||
                entry.SequenceNumber - 1 != LastSequenceNumber)
                return false;

            bool starts = entry.EventType == GameplayEventType.MatchStarted;
            bool aborts = entry.EventType == GameplayEventType.MatchAborted;
            bool completes = entry.EventType == GameplayEventType.MatchCompleted;

            // A pre-start initialization abort is a valid sole event.
            // No other event may precede MatchStarted, and it cannot recur.
            if ((!HasStarted && !starts && !aborts) || (HasStarted && starts))
                return false;

            LastSequenceNumber = entry.SequenceNumber;
            if (starts)
                HasStarted = true;
            if (aborts || completes)
                HasTerminalEvent = true;
            return true;
        }
    }
}
