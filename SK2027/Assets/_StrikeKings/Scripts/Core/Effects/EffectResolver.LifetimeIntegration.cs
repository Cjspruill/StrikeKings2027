namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        internal bool CanProcessActiveLifetimeTransition()
        {
            return Match.IsActive &&
                   !Match.IsResolving &&
                   Match.ActivePlayer != null &&

                   !IsResolvingEffectOperation &&

                   !Match.ZoneManager.IsPublishingChanges &&

                   IsParticipantAvailable(Match.PlayerOne) &&
                   IsParticipantAvailable(Match.PlayerTwo) &&

                   !Match.PlayerOne.ResourceResolver
                       .IsResolvingTransaction &&

                   !Match.PlayerTwo.ResourceResolver
                       .IsResolvingTransaction &&

                   (attacks == null ||
                       (!attacks.IsDeclaringSequence &&
                        !attacks.IsExecutingAttemptOperation));
        }
    }
}