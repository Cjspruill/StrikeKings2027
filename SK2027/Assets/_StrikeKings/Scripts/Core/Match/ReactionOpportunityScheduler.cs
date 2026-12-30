using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // Match-scoped, deterministic scheduling. The existing
    // manager still owns all readiness, timer, claim,
    // selection, commitment, execution and finalization.
    internal sealed class ReactionOpportunityScheduler
    {
        private readonly MatchController controller;
        private readonly ReactionManager manager;

        private readonly Dictionary<
            (int Turn, int Round, MatchPhase Phase,
             int? ActivePlayer, int Player,
             SpecialActivationTiming Timing,
             int? Sequence, int? Attempt),
            ReactionClosure> handled =
                new Dictionary<
                    (int, int, MatchPhase, int?, int,
                     SpecialActivationTiming, int?, int?),
                    ReactionClosure>();

        private int recordedTurn;
        private int recordedRound;
        private ReactionOpportunityContext pendingContext;
        private int pendingWindowId;
        private double? lastObservedSeconds;

        // Exact identity, single-use permits. These are never
        // handed to callers or retained after dispatch.
        private ReactionOpportunityContext openPermit;
        private int? closurePermit;

        public ReactionClosure LastConsumedClosure { get; private set; }

        public ReactionOpenOutcome? LastOpenOutcome { get; private set; }

        internal ReactionOpportunityScheduler(
            MatchController controller)
        {
            this.controller = controller ??
                throw new ArgumentNullException(nameof(controller));

            manager = controller.Reactions;
        }

        // Strict selection must belong to an opening recorded by
        // the match's scheduler, not merely to its manager.
        internal bool OwnsPendingWindow(ReactionManager candidate)
        {
            return ReferenceEquals(manager, candidate) &&
                   pendingContext != null &&
                   manager.CurrentWindowId == pendingWindowId;
        }

        internal bool IsPendingContextCurrent(ReactionManager candidate)
        {
            return OwnsPendingWindow(candidate) && IsCurrentContext(pendingContext);
        }

        internal bool TryConsumeOpenPermit(
            ReactionManager candidate, ReactionOpportunityContext context)
        {
            if (!controller.IsOwnedReactionScheduler(this) ||
                !ReferenceEquals(manager, candidate) ||
                openPermit == null ||
                !ReferenceEquals(openPermit, context))
                return false;

            openPermit = null;
            return true;
        }

        internal bool TryConsumeClosurePermit(
            ReactionManager candidate, int windowId)
        {
            if (!controller.IsOwnedReactionScheduler(this) ||
                !OwnsPendingWindow(candidate) ||
                closurePermit != windowId)
                return false;

            closurePermit = null;
            return true;
        }

        internal bool TryObserveTimestamp(double nowSeconds)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!IsValidTimestamp(nowSeconds) || controller.IsDisposed ||
                (controller.RequiresScheduledReactions &&
                 (!controller.IsOwnedReactionScheduler(this) ||
                  controller.IsExecutingCommand ||
                  controller.IsInitializingMatch ||
                  controller.ZoneManager.IsPublishingChanges ||
                  manager.IsProcessingSelection)) ||
                (lastObservedSeconds.HasValue &&
                 nowSeconds < lastObservedSeconds.Value))
                return false;

            lastObservedSeconds = nowSeconds;
            return true;
        }

        internal static bool IsValidTimestamp(double nowSeconds)
        {
            return !double.IsNaN(nowSeconds) &&
                   !double.IsInfinity(nowSeconds) &&
                   nowSeconds >= 0d;
        }

        // Also called before each timed command to let
        // an available (unclaimed) window expire naturally.
        // Claimed and readiness states are never advanced.
        // A scheduler-owned closure is consumed once only.
        // Terminal lifecycle drains the window immediately; this
        // path records normal, nonterminal closures on timed retry.
        internal bool TryAdvanceAndConsume(double nowSeconds)
        {
            if (!TryObserveTimestamp(nowSeconds))
                return false;

            if (pendingContext == null)
            {
                return true;
            }

            if (manager.CurrentWindowId != pendingWindowId ||
                !controller.HasPendingReactionDecision)
            {
                // An outside caller consumed/replaced the
                // scheduled window. Do not silently skip it.
                return false;
            }

            if (controller.IsExecutingCommand ||
                controller.IsInitializingMatch ||
                manager.IsProcessingSelection)
            {
                return true;
            }

            if (controller.RequiresScheduledReactions)
                manager.CancelInvalidScheduledContext();

            if (manager.CurrentState == ReactionWindowState.Available)
            {
                manager.TryAdvanceTo(pendingWindowId, nowSeconds);
            }

            if (!manager.HasPendingClosure)
            {
                return true;
            }

            return ConsumePendingClosure();
        }

        // Terminal cancellation is clock-independent. The manager
        // either closes an uncommitted decision as Cancelled or
        // retains the finalization of an already committed Special.
        internal bool TryDrainTerminalWindow()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!controller.RequiresScheduledReactions ||
                !controller.IsOwnedReactionScheduler(this) ||
                !controller.Match.IsTerminal ||
                manager.IsProcessingSelection)
                return false;

            if (pendingContext == null)
                return !manager.HasPendingReaction &&
                       !manager.HasPendingSpecialCommitment;

            if (!OwnsPendingWindow(manager) ||
                !manager.TryPrepareTerminalClosure())
                return false;

            return ConsumePendingClosure();
        }

        private bool ConsumePendingClosure()
        {
            if (closurePermit.HasValue || !OwnsPendingWindow(manager))
                return false;

            ReactionClosure closure;
            closurePermit = pendingWindowId;

            try
            {
                if (!manager.TryConsumeClosure(pendingWindowId, out closure))
                    return false;
            }
            finally
            {
                closurePermit = null;
            }

            if (closure == null ||
                closure.WindowId != pendingWindowId ||
                !ReferenceEquals(closure.Context, pendingContext))
            {
                throw new InvalidOperationException(
                    "Scheduled reaction closure identity mismatch.");
            }

            handled.Add(GetKey(pendingContext), closure);
            LastConsumedClosure = closure;
            pendingContext = null;
            pendingWindowId = 0;

            return true;
        }

        // A null command outcome means the opportunity has
        // been handled and gameplay may proceed. A rejected
        // open is NEVER treated as an empty eligible list.
        internal MatchCommandOutcome? TrySchedule(
            ReactionOpportunityContext context,
            double nowSeconds)
        {
            if (!IsValidTimestamp(nowSeconds) ||
                (controller.RequiresScheduledReactions &&
                 !controller.IsOwnedReactionScheduler(this)) ||
                controller.IsDisposed ||
                controller.IsInitializingMatch ||
                controller.IsExecutingCommand ||
                !IsCurrentContext(context))
            {
                return MatchCommandOutcome.InvalidContext;
            }

            if (!TryAdvanceAndConsume(nowSeconds))
            {
                return MatchCommandOutcome.InvalidContext;
            }

            if (controller.HasPendingReactionDecision)
            {
                return MatchCommandOutcome.PendingReaction;
            }

            if (!IsCurrentContext(context))
            {
                return MatchCommandOutcome.InvalidContext;
            }

            if (recordedTurn != context.TurnNumber ||
                recordedRound != context.RoundNumber)
            {
                handled.Clear();

                recordedTurn = context.TurnNumber;
                recordedRound = context.RoundNumber;
            }

            var key = GetKey(context);

            if (handled.ContainsKey(key))
            {
                return null;
            }

            if (openPermit != null)
                return MatchCommandOutcome.InvalidContext;

            ReactionOpenOutcome outcome;
            openPermit = context;
            try
            {
                outcome = manager.OpenReaction(context, nowSeconds);
            }
            finally
            {
                openPermit = null;
            }

            LastOpenOutcome = outcome;

            switch (outcome)
            {
                case ReactionOpenOutcome.NoEligibleChoices:
                    // An empty own-turn evaluation was not a
                    // player decision. A later action (notably the
                    // cleanup exchange) can draw a newly legal Special
                    // in the same phase. Reevaluate before the next
                    // timed action, without displaying empty prompts.
                    // A real closed window remains recorded once.
                    if (!controller.RequiresScheduledReactions ||
                        context.Timing != SpecialActivationTiming.OwnTurnOpenPhase)
                        handled.Add(key, null);
                    return null;

                case ReactionOpenOutcome.Opened:

                    pendingContext = context;
                    pendingWindowId = (int)manager.CurrentWindowId;

                    return MatchCommandOutcome.PendingReaction;

                case ReactionOpenOutcome.WindowPending:
                    return MatchCommandOutcome.PendingReaction;

                default:
                    return MatchCommandOutcome.InvalidContext;
            }
        }

        // The completed closure is retained for the current
        // turn. No-eligible opportunities have no closure.
        internal bool TryGetHandledClosure(
            ReactionOpportunityContext context,
            out ReactionClosure closure)
        {
            closure = null;

            return context != null &&
                   ReferenceEquals(context.Match, controller.Match) &&
                   handled.TryGetValue(GetKey(context), out closure) &&
                   closure != null;
        }

        private bool IsCurrentContext(ReactionOpportunityContext context)
        {
            if (context == null ||
                !ReferenceEquals(context.Match, controller.Match) ||
                !controller.IsActive ||
                controller.HasPendingVictory ||
                context.TurnNumber != controller.TurnNumber ||
                context.RoundNumber != controller.RoundNumber ||
                context.Phase != controller.CurrentPhase ||
                context.ActivePlayerId != controller.Match.ActivePlayerId)
            {
                return false;
            }

            if (!context.IsLiveAttack)
            {
                return !controller.IsResolving;
            }

            AttackChainResolutionSession session = context.Session;

            if (!controller.IsResolving ||
                session == null ||
                !ReferenceEquals(session, controller.Attacks.ActiveSession) ||
                session.IsTerminal ||
                session.Chain.ResolvedAttemptCount != context.AttemptIndex)
            {
                return false;
            }

            switch (context.Timing)
            {
                case SpecialActivationTiming.BeforeOwnAttackAttempt:
                    return session.State == AttackChainResolutionState.Ready &&
                           session.CurrentExecution == null &&
                           session.CurrentAttackResult == null;

                case SpecialActivationTiming.IncomingAttackBeforeDamage:
                    return session.State == AttackChainResolutionState.AwaitingContact &&
                           ReferenceEquals(session.CurrentExecution, context.Execution) &&
                           context.Execution != null &&
                           !context.Execution.CompletionClaimed &&
                           context.Execution.Accuracy != null &&
                           context.Execution.Accuracy.IsSuccessful;

                case SpecialActivationTiming.AfterIncomingAttackDamage:
                    return session.State == AttackChainResolutionState.AwaitingFinalization &&
                           ReferenceEquals(session.CurrentExecution, context.Execution) &&
                           ReferenceEquals(session.CurrentAttackResult, context.Attack) &&
                           context.Execution != null &&
                           context.Execution.CompletionClaimed &&
                           context.Attack != null &&
                           context.Attack.IsContact &&
                           !context.Attack.DefenderDefeated;

                default:
                    return false;
            }
        }

        private static (
            int Turn, int Round, MatchPhase Phase,
            int? ActivePlayer, int Player,
            SpecialActivationTiming Timing,
            int? Sequence, int? Attempt)
            GetKey(ReactionOpportunityContext context)
        {
            return (
                context.TurnNumber,
                context.RoundNumber,
                context.Phase,
                context.ActivePlayerId,
                context.AuthorizedPlayerId,
                context.Timing,
                context.SequenceId,
                context.AttemptIndex);
        }
    }
}

