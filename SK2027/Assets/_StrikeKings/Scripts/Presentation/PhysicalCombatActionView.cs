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
        private PhysicalAttackDraft draft;
        private readonly Dictionary<int, PhysicalCardBinding> handBindings =
            new Dictionary<int, PhysicalCardBinding>();
        private PresentationLifetimeToken handGeneration;
        private int? observedAction;

        private PhysicalEnergyBoardView Board => board != null ? board : (board = GetComponent<PhysicalEnergyBoardView>());
        private PhysicalHandInteractionView Hand => hand != null ? hand : (hand = GetComponent<PhysicalHandInteractionView>());
        private PresentationLifecycleDriver Driver => Board != null ? Board.SourceDriver : null;
        private TabletopLayout Layout => Board != null ? Board.SourceLayout : null;

        public PhysicalCombatBinding CurrentBinding => IsCurrent(binding) ? binding : null;
        public IReadOnlyList<int> OrderedCardIds => CurrentBinding != null ? draft.Order : Array.Empty<int>();
        public IReadOnlyList<int> MatchingActionIndices => CurrentBinding != null ? draft.MatchingIndices : Array.Empty<int>();
        public IReadOnlyList<int> CompleteActionIndices => CurrentBinding != null ? draft.CompleteIndices : Array.Empty<int>();
        public IReadOnlyList<int> NextCardIds => CurrentBinding != null ? draft.NextCardIds : Array.Empty<int>();
        public int? StagedActionIndex => CurrentBinding != null &&
            Driver.SelectedActionIndex(binding.Decision) is int index &&
            draft.CompleteIndices.Contains(index) ? index : (int?)null;
        public bool CanConfirm => StagedActionIndex.HasValue &&
            Driver.IsSelectionReady(binding.Decision) && !Driver.IsSubmissionQueued(binding.Decision);

        private bool TryDecision(out ReleaseSceneDecisionView decision)
        {
            decision = null;
            if (!isActiveAndEnabled || Hand == null || Board == null || Driver == null || Layout == null ||
                Hand.CurrentDecision == null || !ReferenceEquals(Hand.CurrentDecision, Board.RevealedHandDecision))
                return false;
            decision = Driver.RevealedDecision(Hand.CurrentDecision);
            return decision != null && decision.PrivateCardsVisible &&
                !decision.RequiredCleanupDiscardCount.HasValue;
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

        private static PhysicalAttackCandidate[] ReadCandidates(ReleaseSceneDecisionView decision)
        {
            var handIds = new HashSet<int>(decision.OwnHand.Select(c => c.InstanceId));
            var options = new List<PhysicalAttackCandidate>();
            foreach (var a in decision.Actions)
            {
                if (a.Type != GameCommandType.DeclareAttackSequence) continue;
                var ids = a.AttackSelections.Select(s => s.CardInstanceId).ToArray();
                if (ids.Length == 0 || ids.Distinct().Count() != ids.Length ||
                    ids.Any(id => !handIds.Contains(id))) continue;
                options.Add(new PhysicalAttackCandidate(a.Index, ids));
            }
            return options.ToArray();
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
        // an action. It observes external keyboard/pointer selection as well.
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
                var candidates = ReadCandidates(decision);
                if (candidates.Length == 0) return false;
                if (candidates.Select(c => c.ActionIndex).Distinct().Count() != candidates.Length) return false;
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
                draft = new PhysicalAttackDraft(candidates);
                binding = new PhysicalCombatBinding(Hand.CurrentDecision);
                observedAction = null;
            }

            int? selected = Driver.SelectedActionIndex(binding.Decision);
            if (selected != observedAction)
            {
                var selectedOffer = decision.Actions.FirstOrDefault(a => a.Index == selected &&
                    a.Type == GameCommandType.DeclareAttackSequence);
                if (selectedOffer == null || !draft.TrySetOrder(selectedOffer.AttackSelections.Select(s => s.CardInstanceId)))
                    draft.TrySetOrder(Array.Empty<int>());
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
            var ids = draft.Order;
            bool second = role == TabletopAnchorRole.SeatTwoHand;
            bool queued = Driver.IsSubmissionQueued(binding.Decision);
            var next = new HashSet<int>(draft.NextCardIds);
            var attackIndices = new HashSet<int>(decision.Actions
                .Where(a => a.Type == GameCommandType.DeclareAttackSequence).Select(a => a.Index));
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
            if (!IsCurrent(expected) || !draft.MatchingIndices.Contains(actionIndex)) return false;
            var decision = Driver.RevealedDecision(expected.Decision);
            offer = decision?.Actions.FirstOrDefault(a => a.Index == actionIndex &&
                a.Type == GameCommandType.DeclareAttackSequence);
            return offer != null;
        }

        private bool CanEdit(PhysicalCombatBinding expected, Mouse mouse)
            => IsCurrent(expected) && Driver.CanUseRevealedPointer(expected.Decision, mouse);

        private bool SetOrder(PhysicalCombatBinding expected, IReadOnlyList<int> ids, Mouse mouse)
        {
            if (!CanEdit(expected, mouse) || !draft.CanSetOrder(ids)) return false;
            // Editing a staged chain explicitly removes its prior staging.
            // A different non-attack selection is also retired before composing.
            if (Driver.SelectedActionIndex(expected.Decision).HasValue &&
                !Hand.TryClearSelection(expected.Decision, mouse)) return false;
            observedAction = null;
            if (!draft.TrySetOrder(ids)) return false;
            Hand.RefreshNow();
            return RefreshNow();
        }

        // A click appends a legal next card or truncates at an existing card.
        // A complete chain is not automatically staged or submitted.
        public bool TryClickAttackCard(PhysicalHandCardInteraction token, Mouse mouse)
        {
            var expected = CurrentBinding;
            if (expected == null || token == null || !ReferenceEquals(token.Decision, expected.Decision) ||
                !Hand.CanUseCard(token, mouse)) return false;
            var order = draft.Order.ToList();
            int at = order.IndexOf(token.Identity.InstanceId);
            if (at >= 0) order.RemoveRange(at, order.Count - at);
            else order.Add(token.Identity.InstanceId);
            return SetOrder(expected, order, mouse);
        }

        public bool TryUndo(PhysicalCombatBinding expected, Mouse mouse)
            => CanEdit(expected, mouse) && draft.Order.Count > 0 &&
                SetOrder(expected, draft.Order.Take(draft.Order.Count - 1).ToArray(), mouse);

        public bool TryMove(PhysicalCombatBinding expected, int from, int to, Mouse mouse)
        {
            if (!CanEdit(expected, mouse) || from < 0 || to < 0 ||
                from >= draft.Order.Count || to >= draft.Order.Count || from == to) return false;
            var next = draft.Order.ToList();
            int id = next[from]; next.RemoveAt(from); next.Insert(to, id);
            return SetOrder(expected, next, mouse);
        }

        // Same-card-order tier/substitution variants retain distinct host
        // indices. An explicit complete index is required; never infer one.
        public bool TryStage(PhysicalCombatBinding expected, int actionIndex, Mouse mouse)
        {
            if (!CanEdit(expected, mouse) || !draft.CompleteIndices.Contains(actionIndex) ||
                draft.Order.Count == 0 || !Hand.TryGetCardInteraction(new PresentationCardIdentity(
                    expected.Decision.Lifetime.MatchId.Value, draft.Order[0]), out var token)) return false;
            if (!Hand.TryStageAction(token, actionIndex, mouse)) return false;
            return RefreshNow();
        }

        public bool TryConfirm(PhysicalCombatBinding expected, Mouse mouse)
        {
            if (!CanEdit(expected, mouse) || !CanConfirm) return false;
            if (!Hand.TryConfirmSelection(expected.Decision, mouse)) return false;
            return RefreshNow();
        }

        public bool TryCancel(PhysicalCombatBinding expected, Mouse mouse)
            => CanEdit(expected, mouse) && (draft.Order.Count > 0 || StagedActionIndex.HasValue) &&
                SetOrder(expected, Array.Empty<int>(), mouse);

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
            handGeneration = null;
            observedAction = null;
            if (hadBinding && Hand != null && Hand.isActiveAndEnabled) Hand.RefreshNow();
        }
    }
}
