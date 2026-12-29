using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        // Immutable for the life of a controller once returned
        // by the gameplay factory. Legacy fixtures retain Create.
        private bool requiresScheduledReactions;

        public bool RequiresScheduledReactions =>
            requiresScheduledReactions;

        // Runtime match creation. Enable authority before
        // initialization or any gameplay command.
        public static MatchController CreateReactionAware(
            MatchSettings settings)
        {
            MatchController controller = Create(settings);
            controller.requiresScheduledReactions = true;

            controller.Match.AttachSpecialReactionAuthority(
                controller.TryConsumeSpecialReactionOperation,
                controller.TryConsumeSpecialReactionEffect,
                controller.TryConsumeSpecialReactionFailure);

            controller.Match.AttachReactionLifecycle(
                controller.CanSealReactionLifecycle,
                controller.CompleteTerminalReactionLifecycle);

            return controller;
        }

        private enum ReactionDispatchAction
        {
            BeginDraw,
            PlaceEnergy,
            CompleteEnergy,
            DeclareAttack,
            PlayNowOrNever,
            BeginAttackAttempt,
            ResolveAttackContact,
            FinalizeAttackAttempt,
            InterruptAttack,
            CompleteAttack,
            CleanupExchange,
            MandatoryCleanup,
            CompleteEnd
        }

        private ReactionDispatchAction? scheduledReactionDispatch;

        // The permit is private, action-specific, valid for
        // one immediate call only, and cleared even on failure.
        private T DispatchScheduledGameplayCommand<T>(
            ReactionDispatchAction action,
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

            if (scheduledReactionDispatch.HasValue ||
                IsExecutingCommand ||
                IsInitializingMatch)
            {
                throw new InvalidOperationException(
                    "A scheduled gameplay dispatch is already in progress.");
            }

            scheduledReactionDispatch = action;

            try
            {
                return dispatch();
            }
            finally
            {
                scheduledReactionDispatch = null;
            }
        }

        private bool TryConsumeReactionDispatch(
            ReactionDispatchAction expectedAction)
        {
            if (!RequiresScheduledReactions)
            {
                return true;
            }

            if (scheduledReactionDispatch != expectedAction)
            {
                return false;
            }

            // Consume BEFORE validation/mutation. A callback
            // or failed command cannot reuse this permit.
            scheduledReactionDispatch = null;
            return true;
        }

        private MatchCommandOutcome?
            GetAuthorizedGameplayCommandBlockReason(
                ReactionDispatchAction action)
        {
            if (!TryConsumeReactionDispatch(action))
            {
                return MatchCommandOutcome.ReactionAuthorityRequired;
            }

            return GetGameplayCommandBlockReason();
        }

        private MatchCommandOutcome?
            GetAuthorizedAttackResolutionCommandBlockReason(
                AttackChainResolutionSession session,
                ReactionDispatchAction action)
        {
            if (!TryConsumeReactionDispatch(action))
            {
                return MatchCommandOutcome.ReactionAuthorityRequired;
            }

            return GetAttackResolutionCommandBlockReason(session);
        }
    }
}
