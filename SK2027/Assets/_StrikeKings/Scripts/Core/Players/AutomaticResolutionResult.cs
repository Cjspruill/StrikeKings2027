namespace StrikeKings.Core
{
    // Diagnostic values for the trusted match host, not a participant command.
    // Never exposes a live execution, mutable session or private card choice.
    internal readonly struct AutomaticResolutionResult
    {
        internal AutomaticResolutionOutcome Outcome { get; }
        internal AutomaticResolutionOperation Operation { get; }
        internal MatchCommandOutcome? GameplayOutcome { get; }
        internal ReactionSelectionOutcome? ReactionOutcome { get; }

        internal bool MadeProgress =>
            Outcome == AutomaticResolutionOutcome.Progressed ||
            (Outcome == AutomaticResolutionOutcome.MatchCompleted &&
             Operation != AutomaticResolutionOperation.None);

        internal AutomaticResolutionResult(
            AutomaticResolutionOutcome outcome,
            AutomaticResolutionOperation operation = AutomaticResolutionOperation.None,
            MatchCommandOutcome? gameplayOutcome = null,
            ReactionSelectionOutcome? reactionOutcome = null)
        {
            Outcome = outcome;
            Operation = operation;
            GameplayOutcome = gameplayOutcome;
            ReactionOutcome = reactionOutcome;
        }
    }
}
