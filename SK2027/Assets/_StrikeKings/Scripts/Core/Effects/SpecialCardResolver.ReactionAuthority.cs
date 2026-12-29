namespace StrikeKings.Core
{
    public sealed partial class SpecialCardResolver
    {
        private EffectData pendingAuthorizedEffectDefinition;

        // Called through MatchState authority, not directly by
        // a player or AI. Exact definition and resolver identity
        // are required; the permit is consumed once.
        internal bool TryConsumeCommittedEffectAuthority(
            EffectResolver resolver,
            EffectData definition)
        {
            if (!isExecutingSpecial ||
                ActiveCommitment == null ||
                ActiveCommitment.State !=
                    SpecialCardCommitmentState.Resolving ||
                !ReferenceEquals(resolver, effects) ||
                pendingAuthorizedEffectDefinition == null ||
                !ReferenceEquals(
                    pendingAuthorizedEffectDefinition, definition))
            {
                return false;
            }

            pendingAuthorizedEffectDefinition = null;
            return true;
        }
    }
}
