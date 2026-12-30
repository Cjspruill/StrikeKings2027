using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal sealed partial class ReactionManager
    {
        // Array.Empty already supplies a shared immutable zero-length array.
        // No class-owned static field or lifecycle cleanup is needed.
        private static IReadOnlyList<ReactionChoice> NoChoices =>
            Array.Empty<ReactionChoice>();

        private readonly MatchController controller;

        private readonly ReactionValidator validator;

        private DecisionOwnershipManager ownership;

        private ReactionWindow activeWindow;

        private ReactionOpportunityContext activeContext;

        private IReadOnlyList<ReactionChoice> originalOffers =
            NoChoices;

        private long nextWindowId = 1L;

        public MatchState Match =>
            controller.Match;

        public bool HasPendingReaction =>
            activeWindow != null;

        public int? CurrentWindowId =>
            activeWindow?.WindowId;

        public ReactionWindowState? CurrentState =>
            activeWindow?.State;

        public ReactionWindowCloseReason? CurrentCloseReason =>
            activeWindow?.CloseReason;

        internal bool? CurrentWasClaimed => activeWindow?.WasClaimed;

        public double? RemainingClaimSeconds =>
            activeWindow?.RemainingClaimSeconds;

        public int? TurnOwnerId =>
            ownership.TurnOwnerId;

        public int? DecisionOwnerId =>
            ownership.DecisionOwnerId;

        public bool IsAwaitingReadiness =>
            ownership.IsAwaitingReadiness;

        public bool HasPendingClosure =>
            activeWindow != null &&
            activeWindow.IsClosed;

        internal ReactionManager(
            MatchController controller)
        {
            this.controller = controller ??
                throw new ArgumentNullException(
                    nameof(controller));

            validator =
                new ReactionValidator(controller);

            ownership =
                new DecisionOwnershipManager(
                    controller.Match);
        }

        internal ReactionOpenOutcome OpenReaction(
            ReactionOpportunityContext context,
            double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return ReactionOpenOutcome.InvalidContext;
            // A strict match can only open through its own
            // scheduler's immediate context-specific permit.
            if (!controller.TryAuthorizeReactionOpening(this, context))
                return ReactionOpenOutcome.InvalidContext;

            if (HasPendingReaction)
            {
                return ReactionOpenOutcome.WindowPending;
            }

            if (!IsValidTimestamp(nowSeconds) ||
                !IsUsableContext(context))
            {
                return ReactionOpenOutcome.InvalidContext;
            }

            IReadOnlyList<ReactionChoice> choices =
                validator.GetEligibleChoices(context);

            if (choices.Count == 0)
            {
                return ReactionOpenOutcome.NoEligibleChoices;
            }

            if (nextWindowId > int.MaxValue)
            {
                return ReactionOpenOutcome.IdentityExhausted;
            }

            var window = new ReactionWindow(
                (int)nextWindowId,
                context.AuthorizedPlayerId,
                context.TurnNumber,
                context.RoundNumber,
                context.Timing,
                choices,
                Match.Settings.ReactionClaimDurationSeconds,
                context.SequenceId,
                context.AttemptIndex);

            if (!ownership.TryAcquireReaction(
                    context,
                    window,
                    nowSeconds))
            {
                return ReactionOpenOutcome.OwnershipRejected;
            }

            activeContext = context;
            activeWindow = window;
            originalOffers = choices;

            nextWindowId++;

            window.OnGameplayStateCommitted += PublishReactionWindowState;
            window.OnDecisionPauseChanged += PublishDecisionPauseChanged;
            PublishReactionWindowState(window, GameplayEventType.ReactionWindowOffered);

            return ReactionOpenOutcome.Opened;
        }

        internal bool TryConfirmReadiness(
            int expectedWindowId,
            int playerId,
            double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!MatchesWindow(expectedWindowId) ||
                !IsValidTimestamp(nowSeconds) ||
                !ownership.IsReactionOwner(
                    expectedWindowId,
                    playerId) ||
                !ownership.IsAwaitingReadiness ||
                !controller.TryObserveReactionTime(this, nowSeconds))
            {
                return false;
            }

            if (!IsUsableContext(activeContext) ||
                !HasRemainingLegalOffer())
            {
                activeWindow.TryCancel(expectedWindowId);

                return false;
            }

            return ownership.TryConfirmReadiness(
                expectedWindowId,
                playerId,
                nowSeconds);
        }

        internal bool TryAdvanceTo(
            int expectedWindowId,
            double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!MatchesWindow(expectedWindowId) ||
                !IsValidTimestamp(nowSeconds) ||
                activeWindow.IsClosed ||
                activeWindow.State ==
                    ReactionWindowState.Resolving ||
                (controller.RequiresScheduledReactions &&
                 activeWindow.State != ReactionWindowState.Available) ||
                !controller.TryObserveReactionTime(this, nowSeconds))
            {
                return false;
            }

            if (!IsUsableContext(activeContext))
            {
                return activeWindow.TryCancel(
                    expectedWindowId);
            }

            return activeWindow.TryAdvanceTo(
                expectedWindowId,
                nowSeconds);
        }

        internal bool TryClaim(
            int expectedWindowId,
            int playerId,
            double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!MatchesWindow(expectedWindowId) ||
                !IsValidTimestamp(nowSeconds) ||
                !ownership.CanClaimReaction(
                    expectedWindowId,
                    playerId) ||
                !controller.TryObserveReactionTime(this, nowSeconds))
            {
                return false;
            }

            // Evaluate expiration before accepting
            // or revalidating a claim.
            if (!activeWindow.TryAdvanceTo(
                    expectedWindowId,
                    nowSeconds) ||
                activeWindow.IsClosed)
            {
                return false;
            }

            if (!IsUsableContext(activeContext) ||
                !HasRemainingLegalOffer())
            {
                activeWindow.TryCancel(expectedWindowId);

                return false;
            }

            return activeWindow.TryClaim(
                expectedWindowId,
                playerId,
                nowSeconds);
        }

        internal IReadOnlyList<ReactionChoice>
            GetClaimedChoices(
                int expectedWindowId,
                int playerId)
        {
            if (!MatchesWindow(expectedWindowId) ||
                !ownership.CanSelectReactionChoice(
                    expectedWindowId,
                    playerId) ||
                !IsUsableContext(activeContext))
            {
                return NoChoices;
            }

            var legalChoices =
                new List<ReactionChoice>();

            foreach (ReactionChoice choice in
                     activeWindow.EligibleChoices)
            {
                if (validator.TryValidateSelection(
                        activeContext,
                        activeWindow,
                        expectedWindowId,
                        playerId,
                        choice,
                        out _))
                {
                    legalChoices.Add(choice);
                }
            }

            return legalChoices.Count == 0
                ? NoChoices
                : legalChoices.AsReadOnly();
        }

        internal bool TryDecline(
            int expectedWindowId,
            int playerId,
            double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!MatchesWindow(expectedWindowId) ||
                !IsValidTimestamp(nowSeconds) ||
                !ownership.CanDeclineReaction(
                    expectedWindowId,
                    playerId) ||
                !IsUsableContext(activeContext) ||
                !controller.TryObserveReactionTime(this, nowSeconds))
            {
                return false;
            }

            return activeWindow.TryDecline(
                expectedWindowId,
                playerId,
                nowSeconds);
        }

        internal bool TryCancel(
            int expectedWindowId)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            // Strict cancellation is restricted to invalid contexts
            // and the terminal lifecycle. Players use TryDecline.
            return !controller.RequiresScheduledReactions &&
                   MatchesWindow(expectedWindowId) &&
                   activeWindow.TryCancel(
                       expectedWindowId);
        }

        internal bool TryConsumeClosure(
            int expectedWindowId,
            out ReactionClosure closure)
        {
            closure = null;
            if (GameplayObserverMutationGuard.IsActive) return false;

            if (!controller.TryAuthorizeReactionClosure(this, expectedWindowId) ||
                isProcessingSelection ||
                HasPendingSpecialCommitment ||
                !MatchesWindow(expectedWindowId) ||
                !activeWindow.IsClosed)
            {
                return false;
            }

            var completed =
                new ReactionClosure(
                    activeWindow,
                    activeContext,
                    completedSpecials);

            if (!ownership.TryReleaseReaction(
                    activeWindow))
            {
                // A sealed strict match has no next decision owner.
                // Some ownership implementations require an active
                // turn to restore ownership; reset only in this
                // terminal path, after preserving the closure evidence.
                if (!controller.RequiresScheduledReactions ||
                    !Match.IsTerminal)
                    return false;

                ownership = new DecisionOwnershipManager(Match);
            }

            activeWindow.OnGameplayStateCommitted -= PublishReactionWindowState;
            activeWindow.OnDecisionPauseChanged -= PublishDecisionPauseChanged;
            activeWindow = null;
            activeContext = null;
            originalOffers = NoChoices;

            completedSpecials.Clear();

            closure = completed;

            return true;
        }

        internal bool CanProcessTurnDecision(
            int playerId)
        {
            return ownership.CanProcessTurnDecision(
                playerId);
        }

        private bool MatchesWindow(
            int expectedWindowId)
        {
            return activeWindow != null &&
                   activeWindow.WindowId ==
                       expectedWindowId;
        }

        private bool IsUsableContext(
            ReactionOpportunityContext context)
        {
            return context != null &&
                   !controller.IsDisposed &&
                   !controller.HasPendingVictory &&
                   context.MatchesCurrentMatch(Match) &&
                   Match.IsResolving ==
                       context.IsLiveAttack &&
                   Match.TryGetPlayer(
                       context.AuthorizedPlayerId,
                       out PlayerState player) &&
                   !player.IsDisposed &&
                   player.IsActive;
        }

        private bool HasRemainingLegalOffer()
        {
            foreach (ReactionChoice choice in
                     originalOffers)
            {
                if (validator.TryValidateChoice(
                        activeContext,
                        choice,
                        out _))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsValidTimestamp(
            double timestamp)
        {
            return !double.IsNaN(timestamp) &&
                   !double.IsInfinity(timestamp) &&
                   timestamp >= 0d;
        }
    }
}
