using System;

namespace StrikeKings.Core
{
    internal enum SpecialReactionAuthorityOperation
    {
        Commit,
        Execute,
        Finalize,
        MarkFailed
    }

    public sealed partial class MatchState
    {
        // Stored on the MATCH, not on an individual resolver.
        // Constructing an additional resolver cannot bypass it.
        private Func<SpecialCardResolver,
            SpecialReactionAuthorityOperation, bool> specialReactionOperation;

        private Func<EffectResolver, EffectData, bool> specialReactionEffect;

        private Func<SpecialCardCommitment, bool> specialReactionFailure;

        internal void AttachSpecialReactionAuthority(
            Func<SpecialCardResolver,
                SpecialReactionAuthorityOperation, bool> authorizeOperation,
            Func<EffectResolver, EffectData, bool> authorizeEffect,
            Func<SpecialCardCommitment, bool> authorizeFailure)
        {
            if (authorizeOperation == null)
                throw new ArgumentNullException(nameof(authorizeOperation));
            if (authorizeEffect == null)
                throw new ArgumentNullException(nameof(authorizeEffect));
            if (authorizeFailure == null)
                throw new ArgumentNullException(nameof(authorizeFailure));

            if (Status != MatchStatus.NotStarted ||
                specialReactionOperation != null ||
                specialReactionEffect != null ||
                specialReactionFailure != null)
            {
                throw new InvalidOperationException(
                    "Special reaction authority can only be installed once, " +
                    "before match initialization.");
            }

            specialReactionOperation = authorizeOperation;
            specialReactionEffect = authorizeEffect;
            specialReactionFailure = authorizeFailure;
        }

        internal bool TryAuthorizeSpecialReactionOperation(
            SpecialCardResolver resolver,
            SpecialReactionAuthorityOperation operation)
        {
            return specialReactionOperation == null ||
                   specialReactionOperation(resolver, operation);
        }

        internal bool TryAuthorizeSpecialReactionEffect(
            EffectResolver resolver,
            EffectData definition)
        {
            // Finisher resolution does not spend a Special
            // card or a regular-Special allowance.
            return definition == null ||
                   definition.Group != EffectGroup.Special ||
                   specialReactionEffect == null ||
                   specialReactionEffect(resolver, definition);
        }

        internal bool TryAuthorizeSpecialReactionFailure(
            SpecialCardCommitment commitment)
        {
            return specialReactionFailure == null ||
                   specialReactionFailure(commitment);
        }
    }
}
