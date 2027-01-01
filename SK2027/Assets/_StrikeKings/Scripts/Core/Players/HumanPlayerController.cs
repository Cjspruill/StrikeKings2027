using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // P02: one human participant, one match, one pending explicit choice.
    // This is a nonblocking main-thread input adapter. It never polls an
    // engine, changes a card zone, advances the clock, or dispatches P07.
    internal sealed class HumanPlayerController : IPlayerController
    {
        public int PlayerId { get; }
        internal Guid MatchId { get; }
        internal PlayerDecisionSnapshot CurrentDecision { get; private set; }
        internal bool HasPendingSelection => pending != null;

        private GameCommand pending;
        private GameCommandContext? latestContext;

        // An emitted request is never emitted again. P07 still owns
        // duplicate protection across the entire authoritative match.
        // Only the current decision's IDs are needed by this adapter.
        private readonly HashSet<Guid> emittedIds = new HashSet<Guid>();

        internal HumanPlayerController(int playerId, Guid matchId)
        {
            if (playerId < 0)
                throw new ArgumentOutOfRangeException(nameof(playerId));
            if (matchId == Guid.Empty)
                throw new ArgumentException("Match identity is required.", nameof(matchId));

            PlayerId = playerId;
            MatchId = matchId;
        }

        // The trusted host calls this with a freshly authorized snapshot.
        // A first call presents it and returns null; subsequent calls can
        // deliver a single explicitly queued selection. Never auto-select
        // a forced action, claim, decline, or even zero-card cleanup.
        public GameCommand SelectCommand(PlayerDecisionSnapshot decision)
        {
            if (!CanAcceptDecision(decision))
            {
                ClearDecision();
                return null;
            }

            if (!latestContext.HasValue || latestContext.Value != decision.Context)
            {
                pending = null;
                emittedIds.Clear();
                latestContext = decision.Context;
            }

            CurrentDecision = decision;
            if (pending == null)
                return null;

            GameCommand selected = pending;
            pending = null;

            // The host may have refreshed the snapshot while its context
            // remained the same (e.g. a claim clock tick). Revalidate the
            // entire intent against the new offered actions/cleanup set.
            if (!IsStillOffered(decision, selected) ||
                !emittedIds.Add(selected.CommandId))
                return null;

            // Conceal the old view while the trusted host dispatches.
            // A later poll may present a fresh snapshot even on a
            // rejected submission, but no intent is silently replayed.
            CurrentDecision = null;
            return selected;
        }

        // Submit a choice displayed in a snapshot. P05 generates fresh
        // candidate GUIDs on each read, so equal-context UI selections
        // are matched by complete immutable intent, not their old GUID.
        // Queue the actual current candidate rather than trusting an
        // arbitrary caller-created command identity.
        internal bool TryQueueAction(GameCommand selection)
        {
            if (selection == null || !CanQueue(selection.Context) ||
                selection.PlayerId != PlayerId ||
                selection.Type == GameCommandType.ResolveMandatoryCleanup)
                return false;

            for (int index = 0; index < CurrentDecision.LegalActions.Commands.Count; index++)
            {
                var offered = CurrentDecision.LegalActions.Commands[index];
                if (CurrentDecision.IsSelectableAction(index) &&
                    !emittedIds.Contains(offered.CommandId) &&
                    SameOfferedAction(offered, selection))
                {
                    pending = offered;
                    return true;
                }
            }

            return false;
        }

        // P05 deliberately represents mandatory cleanup compactly,
        // rather than creating all combinations in advance. The player
        // explicitly confirms the exact ordered selection (including
        // an empty list if the required count is zero).
        internal bool TryQueueMandatoryCleanup(
            GameCommandContext expectedContext,
            IReadOnlyList<int> selectedInstanceIds)
        {
            if (!CanQueue(expectedContext) || selectedInstanceIds == null)
                return false;

            // Copy before validation; retain no mutable input list.
            var selection = new List<int>(selectedInstanceIds);
            var actions = CurrentDecision.LegalActions;
            if (!actions.ContainsMandatoryCleanupSelection(selection))
                return false;

            pending = actions.CreateMandatoryCleanupCommand(Guid.NewGuid(), selection);
            return true;
        }

        // No second selection may silently replace the first. The UI may
        // explicitly cancel an unconsumed selection and choose again.
        internal bool TryCancelPendingSelection(GameCommandContext expectedContext)
        {
            if (CurrentDecision == null ||
                CurrentDecision.Context != expectedContext || pending == null)
                return false;

            pending = null;
            return true;
        }

        // The host must call on ownership loss, absence of a decision,
        // abort/completion or view teardown, including when this controller
        // is not the one currently being polled. Retain the latest version
        // so an older snapshot cannot reopen a concealed decision.
        internal void ClearDecision()
        {
            CurrentDecision = null;
            pending = null;
        }

        private bool CanAcceptDecision(PlayerDecisionSnapshot decision)
        {
            if (decision == null || decision.PlayerId != PlayerId ||
                !decision.Context.IsValid || decision.Context.MatchId != MatchId ||
                !decision.LegalActions.HasActions)
                return false;

            if (!latestContext.HasValue)
                return true;

            var previous = latestContext.Value;
            // The P07 version is monotonic within its match. A conflicting
            // context with the same version is not a valid refresh.
            return decision.Context.DecisionVersion > previous.DecisionVersion ||
                   decision.Context == previous;
        }

        private bool CanQueue(GameCommandContext expectedContext) =>
            CurrentDecision != null && pending == null &&
            CurrentDecision.Context == expectedContext;

        private static bool IsStillOffered(
            PlayerDecisionSnapshot decision, GameCommand selection)
        {
            if (selection.PlayerId != decision.PlayerId ||
                selection.Context != decision.Context)
                return false;

            if (selection.Type == GameCommandType.ResolveMandatoryCleanup)
                return decision.LegalActions.ContainsMandatoryCleanupSelection(
                    selection.CleanupCardInstanceIds);

            for (int index = 0; index < decision.LegalActions.Commands.Count; index++)
            {
                var offered = decision.LegalActions.Commands[index];
                if (decision.IsSelectableAction(index) && SameOfferedAction(offered, selection))
                    return true;
            }

            return false;
        }

        private static bool SameOfferedAction(GameCommand left, GameCommand right)
        {
            if (left == null || right == null ||
                left.PlayerId != right.PlayerId ||
                left.Context != right.Context ||
                left.Type != right.Type ||
                left.CardInstanceId != right.CardInstanceId ||
                left.DefenderId != right.DefenderId ||
                left.ReactionWindowId != right.ReactionWindowId ||
                !Nullable.Equals(left.SelectedReactionChoice, right.SelectedReactionChoice) ||
                left.CleanupCardInstanceIds != null ||
                right.CleanupCardInstanceIds != null)
                return false;

            var a = left.AttackSequence;
            var b = right.AttackSequence;

            if (ReferenceEquals(a, b))
                return true;
            if (a == null || b == null || a.Count != b.Count)
                return false;

            // A sequence is ordered; assigned tier and requested
            // substitution are part of the participant's exact intent.
            for (int index = 0; index < a.Count; index++)
            {
                var first = a.Selections[index];
                var second = b.Selections[index];
                if (first.CardInstanceId != second.CardInstanceId ||
                    first.AssignedTier != second.AssignedTier ||
                    first.RequestsTierSubstitution != second.RequestsTierSubstitution)
                    return false;
            }

            return true;
        }
    }
}

