using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StrikeKings.Presentation
{
    // Historical visual state. Its decision/card tokens must be revalidated
    // before use. Indices refer to exact offered actions, not invented commands.
    public sealed class PhysicalHandCardInteraction
    {
        public PresentationCardIdentity Identity { get; }
        public PresentationDecisionBinding Decision { get; }
        public PhysicalCardBinding CardBinding { get; }
        public PresentationLifetimeToken InteractionGeneration { get; }
        public PresentationInteractionState State { get; }
        public bool Focused { get; }
        public bool CleanupEligible { get; }
        public bool CanClick { get; }
        public IReadOnlyList<int> OfferedActionIndices { get; }

        internal PhysicalHandCardInteraction(PresentationCardIdentity identity,
            PresentationDecisionBinding decision, PhysicalCardBinding cardBinding,
            PresentationLifetimeToken generation,
            PresentationInteractionState state, bool focused, bool cleanupEligible,
            bool canClick, IEnumerable<int> indices)
        {
            Identity = identity;
            Decision = decision;
            CardBinding = cardBinding;
            InteractionGeneration = generation;
            State = state;
            Focused = focused;
            CleanupEligible = cleanupEligible;
            CanClick = canClick;
            OfferedActionIndices = Array.AsReadOnly(indices.ToArray());
        }
    }

    // Explicitly add to the same tabletop root as PhysicalEnergyBoardView.
    // No input ownership, direct gameplay command, event cursor, or match tick.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhysicalEnergyBoardView))]
    [DefaultExecutionOrder(25)]
    public sealed class PhysicalHandInteractionView : MonoBehaviour
    {
        private sealed class Entry
        {
            internal PhysicalCardView View;
            internal PhysicalHandCardInteraction State;
        }

        private readonly Dictionary<PresentationCardIdentity, Entry> entries =
            new Dictionary<PresentationCardIdentity, Entry>();

        // Offers are immutable for the lifetime of the frozen decision.
        // Avoid re-scanning the full attack catalogue for every card and
        // every presenter lifetime check on every frame.
        private ReleaseSceneDecisionView offerDecision;
        private readonly Dictionary<int, ReleaseSceneActionView[]> offerCache =
            new Dictionary<int, ReleaseSceneActionView[]>();

        private readonly PresentationLifetime lifetime = new PresentationLifetime();
        private PresentationDecisionBinding applied;
        private PresentationCardIdentity? focused;
        private PhysicalEnergyBoardView board;

        private PhysicalEnergyBoardView Board
        {
            get
            {
                if (board == null) board = GetComponent<PhysicalEnergyBoardView>();
                return board;
            }
        }

        private PresentationLifecycleDriver Driver => Board != null ? Board.SourceDriver : null;

        public PresentationDecisionBinding CurrentDecision =>
            isActiveAndEnabled && Board != null && Board.PrivateHandCurrent &&
            ReferenceEquals(applied, Board.RevealedHandDecision) ? applied : null;

        internal PresentationLifetimeToken CurrentInteractionGeneration =>
            CurrentDecision != null ? lifetime.Current : null;

        public PresentationCardIdentity? FocusedCard => CurrentDecision != null ? focused : null;

        public bool TryGetCardInteraction(PresentationCardIdentity identity, out PhysicalHandCardInteraction state)
        {
            state = null;
            if (CurrentDecision == null || !entries.TryGetValue(identity, out var entry) ||
                !Resolve(entry.State, out _, out _, out _)) return false;
            state = entry.State;
            return true;
        }

        internal bool CanUseCard(PhysicalHandCardInteraction token, Mouse mouse)
            => Resolve(token, out _, out _, out _) && Driver.CanUseRevealedPointer(token.Decision, mouse);

        private static bool IsDedicated(GameCommandType type)
            => type == GameCommandType.None || type == GameCommandType.ConfirmReactionReadiness ||
                type == GameCommandType.ClaimReaction || type == GameCommandType.DeclineReaction ||
                type == GameCommandType.ResolveMandatoryCleanup;

        private static bool ReferencesCard(ReleaseSceneActionView action, int instanceId)
            => !IsDedicated(action.Type) && (action.CardInstanceId == instanceId ||
                action.AttackSelections.Any(selection => selection.CardInstanceId == instanceId) ||
                (action.ReactionChoice.HasValue && action.ReactionChoice.Value.CardInstanceId == instanceId));

        private static bool IsSimple(ReleaseSceneActionView action, int instanceId)
            => ReferencesCard(action, instanceId) && action.CardInstanceId == instanceId &&
                action.AttackSelections.Count == 0 && !action.ReactionChoice.HasValue &&
                action.Type != GameCommandType.DeclareAttackSequence &&
                action.Type != GameCommandType.SelectReactionChoice;

        private ReleaseSceneActionView[] Offers(ReleaseSceneDecisionView decision, int instanceId)
        {
            if (!ReferenceEquals(offerDecision, decision))
            {
                offerCache.Clear();
                offerDecision = decision;
            }
            if (!offerCache.TryGetValue(instanceId, out var offers))
            {
                offers = decision.RequiredCleanupDiscardCount.HasValue ? Array.Empty<ReleaseSceneActionView>() :
                    decision.Actions.Where(action => ReferencesCard(action, instanceId)).ToArray();
                offerCache.Add(instanceId, offers);
            }
            return offers;
        }

        private bool TryDecision(PresentationDecisionBinding expected, out ReleaseSceneDecisionView decision)
        {
            decision = null;
            if (!isActiveAndEnabled || expected == null || Board == null || !Board.PrivateHandCurrent ||
                !ReferenceEquals(expected, Board.RevealedHandDecision) ||
                Driver == null || !ReferenceEquals(expected, Driver.CurrentDecision)) return false;
            decision = Driver.RevealedDecision(expected);
            return decision != null && decision.PrivateCardsVisible &&
                decision.Context.MatchId == expected.Lifetime.MatchId &&
                decision.PlayerId == expected.PlayerId;
        }

        private bool Resolve(PhysicalHandCardInteraction token, out ReleaseSceneDecisionView decision,
            out PhysicalCardView card, out ReleaseSceneActionView[] offers)
        {
            decision = null;
            card = null;
            offers = Array.Empty<ReleaseSceneActionView>();
            if (token == null || !lifetime.IsCurrent(token.InteractionGeneration) ||
                !ReferenceEquals(applied, token.Decision) || !TryDecision(token.Decision, out decision) ||
                token.Identity.MatchId != decision.Context.MatchId ||
                !decision.OwnHand.Any(c => c.InstanceId == token.Identity.InstanceId) ||
                !Board.TryGetPrivateHandCard(token.Identity, out card) ||
                !card.IsCurrent(token.CardBinding) ||
                card.RuntimeIdentity(token.CardBinding) != token.Identity) return false;
            offers = Offers(decision, token.Identity.InstanceId);
            return true;
        }

        private void LateUpdate() => RefreshNow();
        private void OnDisable() => DisablePresentation();

        // Explicit owner-side lifetime boundary. Edit Mode does not execute
        // lifecycle messages for a runtime-only behaviour just because enabled
        // changes; this entry point is deterministic in either mode.
        public void SetPresentationEnabled(bool value)
        {
            if (!value)
            {
                enabled = false;
                DisablePresentation();
                return;
            }
            if (enabled) return;
            DisablePresentation(); // also retire bindings if previously disabled outside this API
            enabled = true;
        }

        private void DisablePresentation()
        {
            Clear();
            // The combat composer temporarily reparents the hand's real
            // cards. Retire that presentation now, not one LateUpdate later.
            var combat = GetComponent<PhysicalCombatActionView>();
            if (combat != null) combat.ClearPresentation();
        }
        private void OnApplicationFocus(bool value) { if (!value) Clear(); }

        // Call after the board reconciliation, not before driver capture.
        public bool RefreshNow()
        {
            var expected = Board != null ? Board.RevealedHandDecision : null;
            if (!TryDecision(expected, out var decision))
            {
                Clear();
                return false;
            }
            if (!ReferenceEquals(applied, expected))
            {
                Clear();
                applied = expected;
                lifetime.Begin(expected.Lifetime.MatchId);
            }

            var next = new Dictionary<PresentationCardIdentity, Entry>();
            var draft = Driver.CleanupSelection(expected);
            int? selectedAction = Driver.SelectedActionIndex(expected);
            int? cleanupFocus = Driver.CleanupFocusedCardId(expected);
            bool queued = Driver.IsSubmissionQueued(expected);
            foreach (var source in decision.OwnHand)
            {
                var identity = new PresentationCardIdentity(decision.Context.MatchId, source.InstanceId);
                if (!Board.TryGetPrivateHandCard(identity, out var card) ||
                    card.CurrentBinding == null || next.ContainsKey(identity))
                {
                    ClearEntries(next);
                    Clear();
                    return false;
                }
                var offers = Offers(decision, source.InstanceId);
                bool cleanup = decision.RequiredCleanupDiscardCount.HasValue;
                bool eligible = cleanup && decision.EligibleCleanupCardIds.Contains(source.InstanceId);
                bool selected = cleanup ? draft.Contains(source.InstanceId) :
                    selectedAction.HasValue && offers.Any(a => a.Index == selectedAction.Value);
                bool clickable = !queued && (cleanup
                    ? eligible && (selected || draft.Count < decision.RequiredCleanupDiscardCount.Value)
                    : offers.Length > 0);
                bool isFocused = cleanup ? eligible && cleanupFocus == source.InstanceId : focused == identity;
                var state = queued ? PresentationInteractionState.Resolving :
                    selected ? PresentationInteractionState.Selected :
                    clickable ? PresentationInteractionState.Selectable : PresentationInteractionState.Unavailable;
                var token = new PhysicalHandCardInteraction(identity, expected, card.CurrentBinding, lifetime.Current,
                    state, isFocused, eligible, clickable, offers.Select(a => a.Index));
                next.Add(identity, new Entry { View = card, State = token });
                if (!card.TrySetHandInteraction(token.CardBinding, state, isFocused,
                    clickable ? new Action<Mouse>(mouse => TryClick(token, mouse)) : null))
                {
                    ClearEntries(next);
                    Clear();
                    return false;
                }
            }

            foreach (var pair in entries)
                if (!next.TryGetValue(pair.Key, out var retained) ||
                    !ReferenceEquals(pair.Value.State.CardBinding, retained.State.CardBinding))
                    ClearEntry(pair.Value);
            entries.Clear();
            foreach (var pair in next) entries.Add(pair.Key, pair.Value);
            return true;
        }

        // Real pointer source is checked by the existing driver. A click on a
        // compound/ambiguous offered action only focuses its candidate list.
        public bool TryClick(PhysicalHandCardInteraction expected, Mouse mouse)
        {
            if (!Resolve(expected, out var decision, out _, out var offers) ||
                !Driver.CanUseRevealedPointer(expected.Decision, mouse)) return false;
            if (decision.RequiredCleanupDiscardCount.HasValue)
                return TryToggleCleanup(expected, mouse);
            if (offers.Length == 0) return false;
            var combat = GetComponent<PhysicalCombatActionView>();
            if (combat != null && combat.isActiveAndEnabled &&
                offers.All(a => a.Type == GameCommandType.DeclareAttackSequence))
                return combat.CurrentBinding != null && combat.TryClickAttackCard(expected, mouse);
            if (offers.Length == 1 && IsSimple(offers[0], expected.Identity.InstanceId))
            {
                if (Driver.SelectedActionIndex(expected.Decision) == offers[0].Index)
                    return TryClearSelection(expected.Decision, mouse);
                return TryStageAction(expected, offers[0].Index, mouse);
            }
            focused = expected.Identity;
            RefreshNow();
            return true;
        }

        // Explicit selection of an exact offered index may include an entire
        // attack chain or reaction choice; this layer never assembles one.
        public bool TryStageAction(PhysicalHandCardInteraction expected, int actionIndex, Mouse mouse)
        {
            if (!Resolve(expected, out _, out _, out var offers) ||
                !Driver.CanUseRevealedPointer(expected.Decision, mouse) ||
                !offers.Any(action => action.Index == actionIndex)) return false;
            // The physical composer owns ordinary attack confirmation.
            // A generic hand caller cannot stage a competing tier variant.
            var combat = GetComponent<PhysicalCombatActionView>();
            if (combat != null && combat.isActiveAndEnabled &&
                offers.Any(a => a.Index == actionIndex && a.Type == GameCommandType.DeclareAttackSequence))
                return false;
            bool staged = Driver.TrySelectPointerAction(expected.Decision, actionIndex, mouse);
            if (staged) focused = expected.Identity;
            RefreshNow();
            return staged;
        }

        public bool TryToggleCleanup(PhysicalHandCardInteraction expected, Mouse mouse)
        {
            if (!Resolve(expected, out var decision, out _, out _) ||
                !Driver.CanUseRevealedPointer(expected.Decision, mouse) ||
                !decision.RequiredCleanupDiscardCount.HasValue ||
                !decision.EligibleCleanupCardIds.Contains(expected.Identity.InstanceId)) return false;

            var draft = Driver.CleanupSelection(expected.Decision).ToList();
            if (draft.Contains(expected.Identity.InstanceId)) draft.Remove(expected.Identity.InstanceId);
            else
            {
                if (draft.Count >= decision.RequiredCleanupDiscardCount.Value) return false;
                draft.Add(expected.Identity.InstanceId);
            }
            bool staged = Driver.TrySetPointerCleanup(expected.Decision, draft.Select(id =>
                new PresentationCardIdentity(decision.Context.MatchId, id)).ToArray(), mouse);
            RefreshNow();
            return staged;
        }

        public bool TryClearSelection(PresentationDecisionBinding expected, Mouse mouse)
        {
            if (!TryDecision(expected, out _) || !Driver.CanUseRevealedPointer(expected, mouse)) return false;
            bool cleared = Driver.TryClearPointerSelection(expected, mouse);
            if (cleared) focused = null;
            RefreshNow();
            return cleared;
        }

        // Confirmation is a separate explicit operation, still queued and
        // committed by the host on its normal tick.
        public bool TryConfirmSelection(PresentationDecisionBinding expected, Mouse mouse)
        {
            if (!TryDecision(expected, out var decision) || !Driver.IsSelectionReady(expected) ||
                !Driver.CanUseRevealedPointer(expected, mouse)) return false;
            var combat = GetComponent<PhysicalCombatActionView>();
            int? selected = Driver.SelectedActionIndex(expected);
            if (combat != null && combat.isActiveAndEnabled &&
                decision.Actions.Any(a => a.Index == selected && a.Type == GameCommandType.DeclareAttackSequence))
                return false;
            bool queued = Driver.TryQueuePointerConfirmation(expected, mouse);
            RefreshNow();
            return queued;
        }

        private static void ClearEntry(Entry entry)
        {
            if (entry != null && entry.View != null)
                entry.View.TryClearHandInteraction(entry.State.CardBinding);
        }

        private static void ClearEntries(Dictionary<PresentationCardIdentity, Entry> set)
        {
            foreach (var entry in set.Values) ClearEntry(entry);
        }

        public void Clear()
        {
            ClearEntries(entries);
            entries.Clear();
            offerCache.Clear();
            offerDecision = null;
            lifetime.Invalidate();
            applied = null;
            focused = null;
        }
    }
}
