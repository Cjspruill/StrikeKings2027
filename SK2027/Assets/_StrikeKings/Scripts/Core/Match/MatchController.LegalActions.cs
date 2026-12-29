namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        internal bool CanResolveCleanupExchangeDecision(
            int playerId, int? selectedInstanceId)
        {
            return !GetGameplayCommandBlockReason().HasValue &&
                   !ZoneManager.IsPublishingChanges &&
                   PhaseManager.CanResolveCleanupExchangeDecision(
                       playerId, selectedInstanceId);
        }

        internal bool CanRetrieveCyrusEnergy(int playerId, int instanceId)
        {
            return !GetGameplayCommandBlockReason().HasValue &&
                   !ZoneManager.IsPublishingChanges &&
                   PhaseManager.CanRetrieveCyrusEnergy(playerId, instanceId);
        }
    }
}
