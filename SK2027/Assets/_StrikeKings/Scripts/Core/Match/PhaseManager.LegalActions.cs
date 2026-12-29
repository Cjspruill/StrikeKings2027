namespace StrikeKings.Core
{
    public sealed partial class PhaseManager
    {
        internal bool CanResolveCleanupExchangeDecision(
            int playerId, int? selectedInstanceId)
        {
            if (!CanProcessCleanupPhase(playerId) ||
                LastCompletedCleanupExchangeTurnNumber >= Match.TurnNumber)
            {
                return false;
            }

            return Match.ActivePlayer.CardOperations
                .CanResolveCleanupExchangeDecision(
                    Match.TurnNumber, FailedNowOrNeverThisTurn, selectedInstanceId);
        }

        // Cyrus can retrieve during the initialized own turn between
        // resolved actions, before mandatory cleanup seals the hand.
        // Do not expose an action during pre-draw initialization or End.
        internal bool CanRetrieveCyrusEnergy(int playerId, int instanceId)
        {
            MatchPhase phase = Match.CurrentPhase;

            if (phase != MatchPhase.EnergyPlacement &&
                phase != MatchPhase.Attack &&
                phase != MatchPhase.Cleanup)
            {
                return false;
            }

            return CanProcessOwnTurnPhase(playerId, phase) &&
                   Match.ActivePlayer.CardOperations.LastResolvedTurnNumber == Match.TurnNumber &&
                   Match.ActivePlayer.CardOperations.CanResolveCyrusRetrieval(instanceId);
        }
    }
}
