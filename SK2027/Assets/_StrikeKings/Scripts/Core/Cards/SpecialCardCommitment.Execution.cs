using System;

namespace StrikeKings.Core
{
    public sealed partial class SpecialCardCommitment
    {
        public EffectResolutionResult? EffectResolution
        {
            get;
            private set;
        }

        internal bool TryClaimEffectExecution()
        {
            if (State !=
                SpecialCardCommitmentState.Committed)
            {
                return false;
            }

            State =
                SpecialCardCommitmentState.Resolving;

            return true;
        }

        internal void RecordEffectResolution(
            EffectResolutionResult result)
        {
            if (State !=
                SpecialCardCommitmentState.Resolving)
            {
                throw new InvalidOperationException(
                    "Special effect execution has not " +
                    "been claimed.");
            }

            EffectResolution = result;

            State = result.Success
                ? SpecialCardCommitmentState
                    .AwaitingFinalization
                : SpecialCardCommitmentState.Failed;
        }

        internal void MarkEffectExecutionFailed()
        {
            if (State ==
                SpecialCardCommitmentState.Resolving)
            {
                State =
                    SpecialCardCommitmentState.Failed;
            }
        }
    }
}