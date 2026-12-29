namespace StrikeKings.Core
{
    public sealed partial class PlayerCardOperationResolver
    {
        internal bool CanBeginEffectCardOperation()
        {
            return !GetOperationBlockReason().HasValue &&
                   !player.Cards.DrawSequence.IsResolving &&
                   !player.ZoneManager.IsPublishingChanges &&
                   !player.ResourceResolver.IsResolvingTransaction;
        }
    }
}