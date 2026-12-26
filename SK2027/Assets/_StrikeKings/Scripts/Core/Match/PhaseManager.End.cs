namespace StrikeKings.Core
{
    public sealed partial class PhaseManager
    {
        public bool CanCompleteEndPhase(
            int playerId)
        {
            if (!CanProcessOwnTurnPhase(
                playerId,
                MatchPhase.End))
            {
                return false;
            }

            if (!IsCurrentTurnAttackPhaseCompleted)
                return false;

            if (!IsCurrentTurnCleanupCompleted)
                return false;

            if (HasUnresolvedCards())
                return false;

            return true;
        }

        internal bool TryCompleteEndPhase(
            int playerId)
        {
            if (!CanCompleteEndPhase(playerId))
                return false;

            return TurnManager.TryAdvanceTurn();
        }
    }
}