using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // P07: one main-thread authority per runtime match. The trusted host
    // supplies the independently assigned participant and monotonic clock.
    // A GameCommand never authorizes its own participant or timestamp.
    internal sealed partial class CommandProcessor
    {
        private readonly MatchController controller;
        private readonly LegalActionProvider legalActions;
        private readonly HashSet<Guid> dispatchedCommandIds = new HashSet<Guid>();

        private bool isProcessing;
        private long lastDecisionVersion;
        private GameCommandContext? issuedContext;
        private (int Turn, int Round, MatchPhase Phase, int Owner,
            int? Window, ReactionWindowState? WindowState, bool Resolving)? issuedStamp;

        internal Guid MatchId => controller.MatchId;
        internal bool IsProcessing => isProcessing;

        // Instance-local diagnostic for regression tests and profiling. Only
        // actual complete legal-action enumeration increments this value.
        internal long LegalActionEnumerationCount { get; private set; }

        internal bool BelongsTo(MatchController candidate) =>
            ReferenceEquals(controller, candidate);

        internal CommandProcessor(MatchController controller)
        {
            this.controller = controller ??
                throw new ArgumentNullException(nameof(controller));

            if (!controller.RequiresScheduledReactions || controller.IsDisposed)
                throw new InvalidOperationException(
                    "Participant commands require a live reaction-aware match controller.");

            legalActions = new LegalActionProvider(controller, MatchId);
            controller.AttachParticipantCommandProcessor(this);
        }

        internal int? DecisionOwnerId =>
            !isProcessing && TryReadDecisionStamp(out var stamp)
                ? stamp.Owner
                : (int?)null;

        // Host-only pump for clock/closure handling and an own-turn phase
        // opportunity. No player command or timestamp can initialize it.
        // Call before exposing legal choices, and after a dispatch.
        internal bool RefreshDecision(double nowSeconds)
        {
            if (isProcessing || IsControllerBusy() || !IsMatchAvailable() ||
                !ReactionOpportunityScheduler.IsValidTimestamp(nowSeconds) ||
                !TrySampleTurnClock(nowSeconds))
                return false;

            isProcessing = true;
            try
            {
                if (!controller.ReactionScheduling.TryAdvanceAndConsume(nowSeconds))
                {
                    SynchronizeIssuedDecision();
                    return false;
                }

                if (controller.IsActive && !controller.HasPendingVictory &&
                    !controller.IsResolving && !controller.HasPendingReactionDecision &&
                    controller.ActivePlayer != null &&
                    (controller.CurrentPhase == MatchPhase.BeginDraw ||
                     controller.CurrentPhase == MatchPhase.EnergyPlacement ||
                     controller.CurrentPhase == MatchPhase.Cleanup ||
                     (controller.CurrentPhase == MatchPhase.Attack &&
                      !controller.Match.HasCommittedAttackThisTurn)))
                {
                    MatchCommandOutcome outcome = controller.PrepareOwnTurnReaction(
                        controller.ActivePlayer.PlayerId, nowSeconds);

                    if (outcome != MatchCommandOutcome.Completed &&
                        outcome != MatchCommandOutcome.PendingReaction)
                    {
                        SynchronizeIssuedDecision();
                        return false;
                    }
                }

                SynchronizeIssuedDecision();
                return true;
            }
            finally
            {
                try { ObserveTurnClockAfterOperation(nowSeconds); }
                finally { isProcessing = false; }
            }
        }

        // Does not advance time or gameplay. A repeated query of the
        // same decision reuses the version; it never reveals an owner's
        // context or card options to another participant.
        internal LegalActionSet GetLegalActions(int requestingPlayerId)
        {
            LegalActionSet Empty() =>
                new LegalActionSet(requestingPlayerId, default(GameCommandContext),
                    Array.Empty<GameCommand>());

            if (isProcessing || GameplayObserverMutationGuard.IsActive)
                return Empty();

            SynchronizeIssuedDecision();

            if (!TryReadDecisionStamp(out var stamp) ||
                stamp.Owner != requestingPlayerId)
                return Empty();

            if (!issuedContext.HasValue)
            {
                if (lastDecisionVersion == long.MaxValue)
                    throw new InvalidOperationException("Decision version exhausted.");

                long version = ++lastDecisionVersion;
                issuedContext = new GameCommandContext(
                    MatchId, stamp.Turn, stamp.Round, stamp.Phase, version);
                issuedStamp = stamp;
            }

            LegalActionEnumerationCount++;
            return legalActions.GetLegalActions(requestingPlayerId, issuedContext.Value);
        }

        // Cheap presentation-only freshness check. The exact previously
        // issued context and authoritative stamp must still be valid.
        // Never enumerates actions, issues a context, advances time, or
        // authorizes a command. Submit still validates live legality.
        internal bool IsIssuedDecisionCurrent(int requestingPlayerId, GameCommandContext expected)
        {
            if (isProcessing || GameplayObserverMutationGuard.IsActive ||
                !expected.IsValid || !issuedContext.HasValue ||
                issuedContext.Value != expected || !issuedStamp.HasValue)
                return false;

            if (!TryReadDecisionStamp(out var stamp) || !issuedStamp.Value.Equals(stamp))
            {
                ClearIssuedDecision();
                return false;
            }

            return stamp.Owner == requestingPlayerId;
        }

        // Trusted autonomous progression must invalidate snapshots before
        // a state-changing engine operation not initiated by this processor.
        // Prefer AdvanceAutomaticResolution for normal engine progression.
        internal void InvalidateDecisionForAuthorityTransition()
        {
            if (isProcessing || IsControllerBusy())
                throw new InvalidOperationException("A command is in progress.");

            ClearIssuedDecision();
        }

        internal CommandProcessingResult Submit(
            int submittingPlayerId, GameCommand command, double nowSeconds)
        {
            CommandProcessingResult Reject(CommandProcessingOutcome outcome) =>
                new CommandProcessingResult(command, outcome);

            if (isProcessing || IsControllerBusy())
                return Reject(CommandProcessingOutcome.CommandInProgress);

            if (!IsMatchAvailable())
                return Reject(CommandProcessingOutcome.MatchUnavailable);

            if (command == null)
                return Reject(CommandProcessingOutcome.InvalidCommand);

            if (submittingPlayerId != command.PlayerId ||
                !controller.Match.TryGetPlayer(submittingPlayerId, out PlayerState participant) ||
                participant.IsDisposed || !participant.IsActive)
                return Reject(CommandProcessingOutcome.InvalidParticipant);

            if (dispatchedCommandIds.Contains(command.CommandId))
                return Reject(CommandProcessingOutcome.DuplicateCommand);

            // Unauthorized, stale and illegal inputs never advance the
            // reaction clock or consume a fresh command identity.
            SynchronizeIssuedDecision();

            if (!TryReadDecisionStamp(out var stamp) ||
                stamp.Owner != submittingPlayerId)
                return Reject(CommandProcessingOutcome.NotDecisionOwner);

            if (!issuedContext.HasValue || command.Context != issuedContext.Value)
                return Reject(CommandProcessingOutcome.StaleContext);

            if (!legalActions.IsLegal(command, issuedContext.Value))
                return Reject(CommandProcessingOutcome.IllegalAction);

            if (!ReactionOpportunityScheduler.IsValidTimestamp(nowSeconds) ||
                !TrySampleTurnClock(nowSeconds))
                return Reject(CommandProcessingOutcome.ClockOrSchedulerRejected);

            // A confirmation at the exact deadline cannot reach dispatch.
            // Reaction choices keep their independent authority and clock.
            if (!command.IsReactionCommand && IsTimedOrdinaryDecisionExpired)
                return Reject(CommandProcessingOutcome.StaleContext);

            isProcessing = true;

            try
            {
                // Sample the trusted clock only after static authorization.
                // A claim at the deadline loses to expiration; an untimed
                // claimed selection stays legal regardless of elapsed time.
                if (!controller.ReactionScheduling.TryAdvanceAndConsume(nowSeconds))
                {
                    SynchronizeIssuedDecision();
                    return Reject(CommandProcessingOutcome.ClockOrSchedulerRejected);
                }

                SynchronizeIssuedDecision();

                if (!issuedContext.HasValue || command.Context != issuedContext.Value)
                    return Reject(CommandProcessingOutcome.StaleContext);

                if (!legalActions.IsLegal(command, issuedContext.Value))
                    return Reject(CommandProcessingOutcome.IllegalAction);

                // Reserve before any irreversible action, even if dispatch
                // returns PendingReaction or throws. Retry with a fresh
                // decision/version and identity, never replay this request.
                dispatchedCommandIds.Add(command.CommandId);
                ClearIssuedDecision();

                return Dispatch(command, nowSeconds);
            }
            finally
            {
                try { ObserveTurnClockAfterOperation(nowSeconds); }
                finally { isProcessing = false; }
            }
        }

        private bool IsMatchAvailable() =>
            !controller.IsDisposed &&
            !controller.IsInitializingMatch &&
            controller.IsActive &&
            !controller.HasPendingVictory;

        private bool IsControllerBusy() =>
            !controller.IsDisposed &&
            (controller.IsExecutingCommand ||
             controller.IsInitializingMatch ||
             controller.ZoneManager.IsPublishingChanges ||
             controller.Reactions.IsProcessingSelection);

        private bool TryReadDecisionStamp(
            out (int Turn, int Round, MatchPhase Phase, int Owner,
                 int? Window, ReactionWindowState? WindowState, bool Resolving) stamp)
        {
            stamp = default;

            if (!IsMatchAvailable() || IsControllerBusy())
                return false;

            MatchPhase phase = controller.CurrentPhase;
            if (phase != MatchPhase.BeginDraw && phase != MatchPhase.EnergyPlacement &&
                phase != MatchPhase.Attack && phase != MatchPhase.Cleanup &&
                phase != MatchPhase.End)
                return false;

            ReactionManager manager = controller.Reactions;
            int? owner = manager.DecisionOwnerId;

            if (!owner.HasValue ||
                manager.HasPendingClosure ||
                manager.HasPendingSpecialCommitment ||
                !controller.Match.TryGetPlayer(owner.Value, out PlayerState participant) ||
                participant.IsDisposed || !participant.IsActive)
                return false;

            if (controller.HasPendingReactionDecision)
            {
                if (!manager.CurrentWindowId.HasValue ||
                    !controller.IsCurrentScheduledReactionContext(manager))
                    return false;
            }
            else if (IsTimedOrdinaryDecisionExpired ||
                     (phase == MatchPhase.Attack &&
                      controller.Match.HasCommittedAttackThisTurn) ||
                     !manager.CanProcessTurnDecision(owner.Value))
            {
                // Automatic attack resolution is not a participant choice.
                return false;
            }

            stamp = (controller.TurnNumber, controller.RoundNumber, phase,
                owner.Value, manager.CurrentWindowId, manager.CurrentState,
                controller.IsResolving);

            return true;
        }

        private void SynchronizeIssuedDecision()
        {
            if (issuedContext.HasValue &&
                (!issuedStamp.HasValue || !TryReadDecisionStamp(out var stamp) ||
                 !issuedStamp.Value.Equals(stamp)))
                ClearIssuedDecision();
        }

        private void ClearIssuedDecision()
        {
            issuedContext = null;
            issuedStamp = null;
        }
    }
}
