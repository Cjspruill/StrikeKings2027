namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        public bool CanCompleteEndPhase(int playerId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
                return false;

            return PhaseManager.CanCompleteEndPhase(playerId);
        }

        public PhaseCompletionCommandResult CompleteEndPhase(
            int playerId)
        {
            return ExecutePhaseCompletion(
                playerId,
                PhaseManager.TryCompleteEndPhase,
                ReactionDispatchAction.CompleteEnd);
        }
    }
}
