namespace StrikeKings.Core
{
    public sealed partial class SpecialCardCommitment
    {
        internal bool TryMarkUnexecutedEffectFailed()
        {
            if (State !=
                SpecialCardCommitmentState.Committed)
            {
                return false;
            }

            State =
                SpecialCardCommitmentState.Failed;

            return true;
        }
    }
}