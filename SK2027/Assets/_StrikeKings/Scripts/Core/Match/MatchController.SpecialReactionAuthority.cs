using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private SpecialReactionAuthorityOperation?
            scheduledSpecialReactionOperation;

        internal bool IsAuthorizedReactionManager(ReactionManager manager)
        {
            return manager != null &&
                   (!RequiresScheduledReactions ||
                    (ReferenceEquals(reactionManager, manager) &&
                     reactionScheduling != null &&
                     reactionScheduling.OwnsPendingWindow(manager)));
        }

        internal T DispatchSpecialReactionOperation<T>(
            ReactionManager manager,
            SpecialReactionAuthorityOperation operation,
            Func<T> dispatch)
        {
            if (dispatch == null)
            {
                throw new ArgumentNullException(nameof(dispatch));
            }

            if (!RequiresScheduledReactions)
            {
                return dispatch();
            }

            if (!IsAuthorizedReactionManager(manager) ||
                !manager.IsProcessingSelection ||
                manager.CurrentState != ReactionWindowState.Resolving ||
                IsExecutingCommand ||
                IsInitializingMatch ||
                IsDisposed ||
                !Match.IsActive ||
                scheduledSpecialReactionOperation.HasValue)
            {
                throw new InvalidOperationException(
                    "Only the match-owned resolving reaction " +
                    "may authorize a Special operation.");
            }

            bool requiresCommitment =
                operation != SpecialReactionAuthorityOperation.Commit;

            if (manager.HasPendingSpecialCommitment != requiresCommitment)
            {
                throw new InvalidOperationException(
                    "The Special operation has the wrong commitment state.");
            }

            scheduledSpecialReactionOperation = operation;

            try
            {
                return dispatch();
            }
            finally
            {
                scheduledSpecialReactionOperation = null;
            }
        }

        private bool TryConsumeSpecialReactionOperation(
            SpecialCardResolver resolver,
            SpecialReactionAuthorityOperation operation)
        {
            if (!RequiresScheduledReactions ||
                !ReferenceEquals(resolver, SpecialCards) ||
                scheduledSpecialReactionOperation != operation ||
                operation == SpecialReactionAuthorityOperation.MarkFailed)
            {
                return false;
            }

            scheduledSpecialReactionOperation = null;
            return true;
        }

        private bool TryConsumeSpecialReactionEffect(
            EffectResolver resolver,
            EffectData definition)
        {
            // The guarded card resolver sets the exact effect
            // permit only while dispatching its committed effect.
            return RequiresScheduledReactions &&
                   ReferenceEquals(resolver, Effects) &&
                   SpecialCards.TryConsumeCommittedEffectAuthority(
                       resolver, definition);
        }

        private bool TryConsumeSpecialReactionFailure(
            SpecialCardCommitment commitment)
        {
            if (!RequiresScheduledReactions ||
                commitment == null ||
                !ReferenceEquals(
                    commitment, SpecialCards.ActiveCommitment) ||
                scheduledSpecialReactionOperation !=
                    SpecialReactionAuthorityOperation.MarkFailed)
            {
                return false;
            }

            scheduledSpecialReactionOperation = null;
            return true;
        }
    }
}
