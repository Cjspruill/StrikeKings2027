using System;

namespace StrikeKings.Core
{
    public sealed partial class SpecialCardCommitment
    {
        public SpecialCardFinalization Finalization
        {
            get;
            private set;
        }

        internal bool TryClaimFinalization(
            bool allowUnexecuted = false)
        {
            bool canFinalize =
                State ==
                    SpecialCardCommitmentState
                        .AwaitingFinalization ||

                State ==
                    SpecialCardCommitmentState.Failed ||

                (allowUnexecuted &&
                    State ==
                        SpecialCardCommitmentState
                            .Committed);

            if (!canFinalize)
            {
                return false;
            }

            State =
                SpecialCardCommitmentState.Finalizing;

            return true;
        }

        internal void RestoreFinalizationState(
            SpecialCardCommitmentState previousState)
        {
            if (State !=
                SpecialCardCommitmentState.Finalizing)
            {
                throw new InvalidOperationException(
                    "No Special finalization is active.");
            }

            if (previousState !=
                    SpecialCardCommitmentState
                        .AwaitingFinalization &&
                previousState !=
                    SpecialCardCommitmentState.Failed &&
                previousState !=
                    SpecialCardCommitmentState.Committed)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(previousState));
            }

            State = previousState;
        }

        internal void MarkDiscardCompleted()
        {
            if (State !=
                SpecialCardCommitmentState.Finalizing)
            {
                throw new InvalidOperationException(
                    "Special finalization is not active.");
            }

            State =
                SpecialCardCommitmentState
                    .AwaitingResolutionRelease;
        }

        internal void RecordFinalization(
            SpecialCardFinalization finalization)
        {
            if (State !=
                    SpecialCardCommitmentState
                        .AwaitingResolutionRelease ||
                finalization == null ||
                !ReferenceEquals(
                    finalization.Commitment,
                    this))
            {
                throw new InvalidOperationException(
                    "Special finalization cannot be recorded.");
            }

            Finalization = finalization;

            State =
                SpecialCardCommitmentState.Finalized;
        }
    }
}