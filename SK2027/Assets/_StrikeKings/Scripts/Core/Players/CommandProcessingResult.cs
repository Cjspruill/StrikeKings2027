using System;

namespace StrikeKings.Core
{
    // Scalar evidence for the submitted participant. Do not return live
    // sessions, opponent cards, or engine-only resolution capabilities.
    internal sealed class CommandProcessingResult
    {
        internal Guid? CommandId { get; }
        internal GameCommandType? CommandType { get; }
        internal CommandProcessingOutcome Outcome { get; }
        internal bool WasDispatched { get; }
        internal MatchCommandOutcome? GameplayOutcome { get; }
        internal ReactionSelectionOutcome? ReactionOutcome { get; }
        internal PlayerCardOperationOutcome? CardOperationOutcome { get; }

        // Commitment evidence applies to attacks, Now or Never, and
        // reaction Specials, not ordinary phase transitions.
        internal bool WasCommitted { get; }
        internal bool WasFinalized { get; }

        internal bool Success =>
            Outcome == CommandProcessingOutcome.Completed ||
            Outcome == CommandProcessingOutcome.MatchCompleted;

        internal CommandProcessingResult(
            GameCommand command,
            CommandProcessingOutcome outcome,
            bool wasDispatched = false,
            MatchCommandOutcome? gameplayOutcome = null,
            ReactionSelectionOutcome? reactionOutcome = null,
            PlayerCardOperationOutcome? cardOperationOutcome = null,
            bool wasCommitted = false,
            bool wasFinalized = false)
        {
            CommandId = command?.CommandId;
            CommandType = command?.Type;
            Outcome = outcome;
            WasDispatched = wasDispatched;
            GameplayOutcome = gameplayOutcome;
            ReactionOutcome = reactionOutcome;
            CardOperationOutcome = cardOperationOutcome;
            WasCommitted = wasCommitted;
            WasFinalized = wasFinalized;
        }
    }
}
