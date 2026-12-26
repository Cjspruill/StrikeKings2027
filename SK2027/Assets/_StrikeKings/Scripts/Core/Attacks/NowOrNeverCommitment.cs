using System;

namespace StrikeKings.Core
{
    public sealed class NowOrNeverCommitment
    {
        internal MatchState Match { get; }

        public int PlayerId { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public CardInstance Card { get; }

        public int CardInstanceId => Card.InstanceId;

        public int AvailableEnergyAtCommitment { get; }

        internal NowOrNeverCommitment(
            MatchState match,
            NowOrNeverValidationResult validation)
        {
            Match = match
                ?? throw new ArgumentNullException(nameof(match));

            if (!validation.IsValid ||
                validation.Card == null ||
                !validation.AvailableEnergy.HasValue)
            {
                throw new ArgumentException(
                    "A valid Now or Never declaration is required.",
                    nameof(validation));
            }

            PlayerId = validation.PlayerId;
            TurnNumber = validation.TurnNumber;
            RoundNumber = validation.RoundNumber;

            Card = validation.Card;

            AvailableEnergyAtCommitment =
                validation.AvailableEnergy.Value;
        }

        public NowOrNeverExecutionState State
        {
            get;
            private set;
        } = NowOrNeverExecutionState.Committed;

        public NowOrNeverExecution Execution
        {
            get;
            private set;
        }

        public ResourceTransactionResult? ExecutionCostTransaction
        {
            get;
            private set;
        }

        internal bool TryClaimExecution()
        {
            if (State != NowOrNeverExecutionState.Committed)
                return false;

            State = NowOrNeverExecutionState.PreparingExecution;

            return true;
        }

        internal void ReleaseExecutionClaim()
        {
            if (State !=
                NowOrNeverExecutionState.PreparingExecution)
            {
                throw new InvalidOperationException(
                    "No execution preparation is active.");
            }

            State = NowOrNeverExecutionState.Committed;
        }

        internal void BeginExecution()
        {
            if (State !=
                NowOrNeverExecutionState.PreparingExecution)
            {
                throw new InvalidOperationException(
                    "Execution has not been prepared.");
            }

            State = NowOrNeverExecutionState.Executing;
        }

        internal void RecordExecutionCost(
            ResourceTransactionResult transaction)
        {
            if (State != NowOrNeverExecutionState.Executing ||
                ExecutionCostTransaction.HasValue)
            {
                throw new InvalidOperationException(
                    "Execution cost cannot be recorded.");
            }

            ExecutionCostTransaction = transaction;
        }

        internal void RecordExecution(
            NowOrNeverExecution execution)
        {
            if (State != NowOrNeverExecutionState.Executing ||
                execution == null ||
                !ReferenceEquals(
                    execution.Commitment,
                    this) ||
                !ExecutionCostTransaction.HasValue ||
                !ExecutionCostTransaction.Value.Success)
            {
                throw new InvalidOperationException(
                    "Execution cannot be recorded.");
            }

            Execution = execution;

            State =
                NowOrNeverExecutionState.AwaitingFinalization;
        }

        internal void MarkExecutionFailed()
        {
            if (State == NowOrNeverExecutionState.Executing ||
                State ==
                    NowOrNeverExecutionState.PreparingExecution)
            {
                State = NowOrNeverExecutionState.Failed;
            }
        }

        public NowOrNeverFinalization Finalization
        {
            get;
            private set;
        }

        public bool IsFinalized =>
            State == NowOrNeverExecutionState.Finalized;

        internal bool TryClaimFinalization()
        {
            if (State !=
                    NowOrNeverExecutionState.AwaitingFinalization &&
                State != NowOrNeverExecutionState.Failed &&
                State != NowOrNeverExecutionState.Committed)
            {
                return false;
            }

            State = NowOrNeverExecutionState.Finalizing;

            return true;
        }

        internal void RestoreFinalizationState(
            NowOrNeverExecutionState previousState)
        {
            if (State != NowOrNeverExecutionState.Finalizing)
            {
                throw new InvalidOperationException(
                    "No finalization is active.");
            }

            if (previousState !=
                    NowOrNeverExecutionState.AwaitingFinalization &&
                previousState !=
                    NowOrNeverExecutionState.Failed &&
                previousState !=
                    NowOrNeverExecutionState.Committed)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(previousState));
            }

            State = previousState;
        }

        internal void MarkDiscardCompleted()
        {
            if (State != NowOrNeverExecutionState.Finalizing)
            {
                throw new InvalidOperationException(
                    "Finalization is not active.");
            }

            State =
                NowOrNeverExecutionState.AwaitingResolutionRelease;
        }

        internal void RecordFinalization(
            NowOrNeverFinalization finalization)
        {
            if (State !=
                    NowOrNeverExecutionState
                        .AwaitingResolutionRelease ||
                finalization == null ||
                !ReferenceEquals(
                    finalization.Commitment,
                    this))
            {
                throw new InvalidOperationException(
                    "Finalization cannot be recorded.");
            }

            Finalization = finalization;

            State = NowOrNeverExecutionState.Finalized;
        }
    }
}