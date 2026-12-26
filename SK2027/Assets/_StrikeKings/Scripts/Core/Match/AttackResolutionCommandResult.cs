namespace StrikeKings.Core
{
    public sealed class AttackResolutionCommandResult<T>
        where T : struct
    {
        public MatchCommandOutcome Outcome { get; }

        public T? OperationResult { get; }

        public AttackChainResolutionState? StateBefore { get; }

        public AttackChainResolutionState? StateAfter { get; }

        public AttackSequenceResolutionResult SequenceResult { get; }

        public ResourceVictoryCommandResult ResourceVictory { get; }

        public bool ResolutionLockHeld { get; }

        public bool WasDispatched =>
            OperationResult.HasValue;

        public bool Success =>
            Outcome == MatchCommandOutcome.Completed ||
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool SequenceEnded =>
            SequenceResult != null;

        public bool IsMatchCompleted =>
            Outcome == MatchCommandOutcome.MatchCompleted;

        public bool VictoryResolutionAttempted =>
            ResourceVictory != null;

        public PhaseCompletionCommandResult PhaseCompletion { get; }

        public bool AttackPhaseCompleted =>
            PhaseCompletion != null &&
            PhaseCompletion.Success;

        internal AttackResolutionCommandResult(
            MatchCommandOutcome outcome,
            AttackChainResolutionState? stateBefore,
            AttackChainResolutionState? stateAfter,
            bool resolutionLockHeld,
            T? operationResult = null,
            AttackSequenceResolutionResult sequenceResult = null,
            ResourceVictoryCommandResult resourceVictory = null,
            PhaseCompletionCommandResult phaseCompletion = null)
        {
            Outcome = outcome;
            OperationResult = operationResult;

            StateBefore = stateBefore;
            StateAfter = stateAfter;

            ResolutionLockHeld = resolutionLockHeld;
            SequenceResult = sequenceResult;
            ResourceVictory = resourceVictory;
            PhaseCompletion = phaseCompletion;
        }
    }
}