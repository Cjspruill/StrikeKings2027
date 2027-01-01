using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StrikeKings.Presentation
{
    // A decision-scoped token for UI callbacks. Retired after a different
    // decision, retired hand card binding, component disable or concealment.
    public sealed class PhysicalCombatBinding
    {
        public PresentationDecisionBinding Decision { get; }
        internal PhysicalCombatBinding(PresentationDecisionBinding decision) { Decision = decision; }
    }

    // Moves the real private-hand views temporarily; no copied card faces,
    // no public-zone membership changes, direct commands or host advancement.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhysicalHandInteractionView))]
    [DefaultExecutionOrder(35)]
    public sealed class PhysicalCombatActionView : MonoBehaviour
    {
        private PhysicalEnergyBoardView board;
        private PhysicalHandInteractionView hand;
        private PhysicalCombatBinding binding;
        private AttackCompositionDraft draft;
        private int draftRevision;
        private readonly HashSet<int> attackIndices = new HashSet<int>();
        private readonly Dictionary<int, PhysicalCardBinding> handBindings =
            new Dictionary<int, PhysicalCardBinding>();
        private PresentationLifetimeToken handGeneration;
        private int? observedAction;

        private PhysicalEnergyBoardView Board => board != null ? board : (board = GetComponent<PhysicalEnergyBoardView>());
        private PhysicalHandInteractionView Hand => hand != null ? hand : (hand = GetComponent<PhysicalHandInteractionView>());
        private PresentationLifecycleDriver Driver => Board != null ? Board.SourceDriver : null;
        private TabletopLayout Layout => Board != null ? Board.SourceLayout : null;

        public PhysicalCombatBinding CurrentBinding => IsCurrent(binding) ? binding : null;
        public IReadOnlyList<int> OrderedCardIds => CurrentBinding != null ? draft.DisplayOrder : Array.Empty<int>();
        public IReadOnlyList<int> SelectionChronology => CurrentBinding != null ? draft.SelectionChronology : Array.Empty<int>();
        public int? CanonicalActionIndex => CurrentBinding != null ? draft.Current?.ActionIndex : null;
        public IReadOnlyList<int> MatchingActionIndices => CompleteActionIndices;
        public IReadOnlyList<int> CompleteActionIndices => CanonicalActionIndex is int index
            ? (IReadOnlyList<int>)Array.AsReadOnly(new[] { index }) : Array.Empty<int>();
        public IReadOnlyList<int> NextCardIds => CurrentBinding != null ? draft.NextCardIds : Array.Empty<int>();
        public int PlacedEnergy => CurrentBinding != null ? draft.PlacedEnergy : 0;
        public long ReservedEnergy => CurrentBinding != null ? draft.ReservedEnergy : 0;
        public int RunningEnergy => CurrentBinding != null ? draft.RunningEnergy : 0;
        public int DraftRevision => CurrentBinding != null ? draftRevision : 0;
        public int? StagedActionIndex => CurrentBinding != null &&
            Driver.SelectedActionIndex(binding.Decision) == draft.Current?.ActionIndex
                ? draft.Current?.ActionIndex : null;
        public bool CanConfirm => CurrentBinding != null && draft.CanConfirm &&
            !Driver.IsSubmissionQueued(binding.Decision);

        private bool TryDecision(out ReleaseSceneDecisionView decision)
        {
            decision = null;
            if (!isActiveAndEnabled || Hand == null || Board == null || Driver == null || Layout == null ||
                Hand.CurrentDecision == null || !ReferenceEquals(Hand.CurrentDecision, Board.RevealedHandDecision))
                return false;
            decision = Driver.RevealedDecision(Hand.CurrentDecision);
            return decision != null && decision.PrivateCardsVisible &&
                !decision.RequiredCleanupDiscardCount.HasValue && decision.AttackComposition != null;
        }

        private bool IsCurrent(PhysicalCombatBinding expected)
        {
            if (expected == null || !ReferenceEquals(expected, binding) ||
                !TryDecision(out var decision) || !ReferenceEquals(expected.Decision, Hand.CurrentDecision) ||
                draft == null || decision.OwnHand.Count != handBindings.Count) return false;
            foreach (var source in decision.OwnHand)
            {
                var id = new PresentationCardIdentity(decision.Context.MatchId, source.InstanceId);
                if (!handBindings.TryGetValue(source.InstanceId, out var cardBinding) ||
                    !Hand.TryGetCardInteraction(id, out var state) ||
                    !ReferenceEquals(state.InteractionGeneration, handGeneration) ||
                    !ReferenceEquals(state.CardBinding, cardBinding)) return false;
            }
            return true;
        }

        private void LateUpdate() => RefreshNow();
        private void OnDisable() => ClearPresentation();

        // Explicit owner-side disable/enable; do not depend on Unity sending
        // a lifecycle callback when an Edit Mode harness sets enabled.
        // The runtime lifecycle callback above remains the fallback.
        public void SetPresentationEnabled(bool value)
        {
            if (!value)
            {
                enabled = false;
                ClearPresentation();
                return;
            }
            if (enabled) return;
            ClearPresentation();
            enabled = true;
        }
        private void OnApplicationFocus(bool focused) { if (!focused) ClearPresentation(); }

        // Call after the board and hand presenter capture. This never stages
        // an action. External selections retire the private draft; they never
        // reconstruct a previously retired chronology or select a variant.
        public bool RefreshNow()
        {
            if (!TryDecision(out var decision))
            {
                ClearPresentation();
                return false;
            }
            if (!IsCurrent(binding))
            {
                ClearPresentation();
                foreach (var action in decision.Actions)
                    if (action.Type == GameCommandType.DeclareAttackSequence) attackIndices.Add(action.Index);
                foreach (var source in decision.OwnHand)
                {
                    var id = new PresentationCardIdentity(decision.Context.MatchId, source.InstanceId);
                    if (!Hand.TryGetCardInteraction(id, out var state) ||
                        (handGeneration != null && !ReferenceEquals(state.InteractionGeneration, handGeneration)))
                    {
                        ClearPresentation();
                        return false;
                    }
                    handGeneration = state.InteractionGeneration;
                    handBindings.Add(source.InstanceId, state.CardBinding);
                }
                draft = new AttackCompositionDraft(decision.AttackComposition);
                binding = new PhysicalCombatBinding(Hand.CurrentDecision);
                observedAction = Driver.SelectedActionIndex(binding.Decision);
            }

            int? selected = Driver.SelectedActionIndex(binding.Decision);
            if (selected != observedAction)
            {
                draft.Clear();
                draftRevision++;
                observedAction = selected;
            }

            if (!PlaceDraft(decision))
            {
                ClearPresentation();
                return false;
            }
            return true;
        }

        private bool PlaceDraft(ReleaseSceneDecisionView decision)
        {
            if (!Board.RevealedHandRole.HasValue) return false;
            var role = Board.RevealedHandRole.Value;
            var ids = draft.DisplayOrder;
            bool second = role == TabletopAnchorRole.SeatTwoHand;
            bool queued = Driver.IsSubmissionQueued(binding.Decision);
            var next = new HashSet<int>(draft.NextCardIds);

            for (int i = 0; i < decision.OwnHand.Count; i++)
            {
                var source = decision.OwnHand[i];
                var identity = new PresentationCardIdentity(decision.Context.MatchId, source.InstanceId);
                if (!Board.TryGetPrivateHandCard(identity, out var card)) return false;
                int index = -1;
                for (int j = 0; j < ids.Count; j++) if (ids[j] == source.InstanceId) { index = j; break; }
                if (index < 0)
                {
                    if (!card.TryPlaceInRow(card.CurrentBinding, Layout, role, i, decision.OwnHand.Count))
                        return false;
                    if (!Hand.TryGetCardInteraction(identity, out var handToken)) return false;
                    if (handToken.OfferedActionIndices.Count > 0 &&
                        handToken.OfferedActionIndices.All(attackIndices.Contains))
                    {
                        bool eligible = !queued && next.Contains(source.InstanceId);
                        var state = queued ? PresentationInteractionState.Resolving : eligible
                            ? PresentationInteractionState.Selectable : PresentationInteractionState.Unavailable;
                        if (!card.TrySetHandInteraction(handToken.CardBinding, state, false, eligible
                            ? new Action<Mouse>(mouse => TryClickAttackCard(handToken, mouse)) : null)) return false;
                    }
                    continue;
                }
                if (!card.TryPlaceInRow(card.CurrentBinding, Layout, TabletopAnchorRole.Combat,
                    second ? ids.Count - 1 - index : index, ids.Count)) return false;
                if (second) card.transform.localRotation = Quaternion.Euler(0, 180, 0);
                // Partial drafts are presentation-only; feedback still uses
                // the original hand card and current authorized click token.
                if (!Hand.TryGetCardInteraction(identity, out var token) ||
                    !card.TrySetHandInteraction(token.CardBinding,
                       queued ? PresentationInteractionState.Resolving : PresentationInteractionState.Selected,
                       false, queued ? null : new Action<Mouse>(mouse => TryClickAttackCard(token, mouse))))
                    return false;
            }
            return true;
        }

        // Surface the exact authorized host description, including AssignedTier
        // and RequestsTierSubstitution for each selection. Never fabricate a variant.
        public bool TryGetMatchingOffer(PhysicalCombatBinding expected, int actionIndex, out ReleaseSceneActionView offer)
        {
            offer = null;
            if (!IsCurrent(expected) || draft.Current?.ActionIndex != actionIndex) return false;
            var decision = Driver.RevealedDecision(expected.Decision);
            offer = decision?.Actions.FirstOrDefault(a => a.Index == actionIndex &&
                a.Type == GameCommandType.DeclareAttackSequence);
            return offer != null;
        }

        private bool CanEdit(PhysicalCombatBinding expected, Mouse mouse)
            => IsCurrent(expected) && Driver.CanUseRevealedPointer(expected.Decision, mouse);

        private bool SetChronology(PhysicalCombatBinding expected, IReadOnlyList<int> ids, Mouse mouse)
        {
            if (!CanEdit(expected, mouse) || !draft.CanSetChronology(ids)) return false;
            // An accepted edit retires any prior non-composer selection.
            // Invalid edits leave both the preview and its budget untouched.
            if (Driver.SelectedActionIndex(expected.Decision).HasValue &&
                !Hand.TryClearSelection(expected.Decision, mouse)) return false;
            observedAction = Driver.SelectedActionIndex(expected.Decision);
            if (!draft.TrySetChronology(ids)) return false;
            draftRevision++;
            Hand.RefreshNow();
            return RefreshNow();
        }

        // Click chronology is independent from the display order. Clicking
        // a placed card removes just that card and reassigns the whole chain.
        public bool TryClickAttackCard(PhysicalHandCardInteraction token, Mouse mouse)
        {
            var expected = CurrentBinding;
            if (expected == null || token == null || !ReferenceEquals(token.Decision, expected.Decision) ||
                !Hand.CanUseCard(token, mouse)) return false;
            var chronology = draft.SelectionChronology.ToList();
            int id = token.Identity.InstanceId;
            if (!chronology.Remove(id)) chronology.Add(id);
            return SetChronology(expected, chronology, mouse);
        }

        public bool TryUndo(PhysicalCombatBinding expected, Mouse mouse)
            => CanEdit(expected, mouse) && draft.SelectionChronology.Count > 0 &&
                SetChronology(expected, draft.SelectionChronology.Take(draft.SelectionChronology.Count - 1).ToArray(), mouse);

        // No manual display-order moves or tier variant staging. Exactly
        // one confirmation stages the canonical host offer and queues it.
        public bool TryConfirm(PhysicalCombatBinding expected, Mouse mouse)
        {
            if (!CanEdit(expected, mouse) || !RefreshNow() || !IsCurrent(expected) || !CanConfirm)
                return false;
            int index = draft.Current.ActionIndex;
            if (!Driver.TrySelectPointerAction(expected.Decision, index, mouse))
                return false;
            observedAction = index;
            bool queued = Driver.SelectedActionIndex(expected.Decision) == index &&
                Driver.TryQueuePointerConfirmation(expected.Decision, mouse);
            if (!queued)
            {
                // A failed queue is not a separate staged variant. Clear
                // only while the same authorized pointer still owns it.
                if (Driver.CanUseRevealedPointer(expected.Decision, mouse))
                    Driver.TryClearPointerSelection(expected.Decision, mouse);
                observedAction = Driver.SelectedActionIndex(expected.Decision);
            }
            Hand.RefreshNow();
            RefreshNow();
            return queued;
        }

        public bool TryCancel(PhysicalCombatBinding expected, Mouse mouse)
            => CanEdit(expected, mouse) && (draft.SelectionChronology.Count > 0 ||
                Driver.SelectedActionIndex(expected.Decision).HasValue) &&
                SetChronology(expected, Array.Empty<int>(), mouse);

        // Only restores positions of still-authorized cards. The board owns
        // their actual lifetime and synchronously destroys them on a cover.
        public void ClearPresentation()
        {
            bool hadBinding = binding != null;
            if (binding != null && Board != null && Layout != null && Driver != null &&
                ReferenceEquals(binding.Decision, Board.RevealedHandDecision) &&
                Board.RevealedHandRole.HasValue)
            {
                var revealed = Driver.RevealedDecision(binding.Decision);
                if (revealed != null)
                    for (int i = 0; i < revealed.OwnHand.Count; i++)
                    {
                        var id = new PresentationCardIdentity(revealed.Context.MatchId, revealed.OwnHand[i].InstanceId);
                        if (Board.TryGetPrivateHandCard(id, out var card))
                            card.TryPlaceInRow(card.CurrentBinding, Layout, Board.RevealedHandRole.Value,
                                i, revealed.OwnHand.Count);
                    }
            }
            binding = null;
            draft = null;
            handBindings.Clear();
            attackIndices.Clear();
            draftRevision = 0;
            handGeneration = null;
            observedAction = null;
            if (hadBinding && Hand != null && Hand.isActiveAndEnabled) Hand.RefreshNow();
        }
    }
}
