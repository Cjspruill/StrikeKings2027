using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine.InputSystem;

namespace StrikeKings.Presentation
{
    // Opaque binding of one authorized decision and visual generation.
    // No private card data or command authority is carried by the token.
    public sealed class PresentationDecisionBinding
    {
        public PresentationLifetimeToken Lifetime { get; }
        public int PlayerId { get; }

        internal PresentationDecisionBinding(PresentationLifetimeToken lifetime, int playerId)
        {
            Lifetime = lifetime;
            PlayerId = playerId;
        }
    }

    // Main-thread, single active presenter. Do not run concurrently with
    // ReleaseMatchView. The host still owns physical enrollment and dispatch.
    public sealed class PresentationMatchInteraction
    {
        private readonly ReleaseMatchSceneHost host;
        private readonly PresentationLifetime lifetime = new PresentationLifetime();
        private ReleaseSceneDecisionView decision;
        private PresentationDecisionBinding binding;
        private long enrollment;
        private int? revealedOwner;
        private Guid? revealedMatch;
        private int? selectedAction;
        private readonly List<int> cleanupDraft = new List<int>();
        private int cleanupCursor;
        private bool ready;
        private bool submissionQueued;

        public PresentationMatchInteraction(ReleaseMatchSceneHost host)
        {
            this.host = host != null ? host : throw new ArgumentNullException(nameof(host));
        }

        public PresentationDecisionBinding Synchronize()
        {
            var current = host == null ? null : host.CurrentDecision;
            if (current == null || host.MatchId != current.Context.MatchId)
            {
                // Normal command dispatch can temporarily leave no decision.
                // Preserve the same owner's pass-control acknowledgement only
                // across that transient gap. The presenter must Invalidate on focus loss.
                bool retain = host != null && host.HasSession && !host.StopPending &&
                    host.Status == MatchStatus.Active && host.MatchId == revealedMatch &&
                    enrollment == host.PhysicalEnrollmentRevision;
                Forget(!retain);
                return null;
            }

            if (IsCurrent(binding)) return binding;
            bool sameOwner = revealedOwner == current.PlayerId &&
                revealedMatch == current.Context.MatchId && enrollment == host.PhysicalEnrollmentRevision;
            Forget(!sameOwner);
            enrollment = host.PhysicalEnrollmentRevision;
            // Clear inherited/previous staged action before taking ownership.
            if (!host.TryClearSelection(current))
            {
                Forget(true);
                return null;
            }
            decision = current;
            binding = new PresentationDecisionBinding(lifetime.Begin(current.Context.MatchId), current.PlayerId);
            return binding;
        }

        public bool IsCurrent(PresentationDecisionBinding expected)
            => host != null && expected != null && ReferenceEquals(expected, binding) &&
                lifetime.IsCurrent(expected.Lifetime) && decision != null &&
                host.MatchId == expected.Lifetime.MatchId &&
                enrollment == host.PhysicalEnrollmentRevision &&
                ReferenceEquals(decision, host.CurrentDecision);

        // Call on focus loss, screen cover, disable or owner teardown.
        public void Invalidate()
        {
            if (IsCurrent(binding)) host.TryClearSelection(decision);
            if (host != null) host.ClearPassControlAcknowledgement();
            Forget(true);
        }

        private void Forget(bool conceal)
        {
            lifetime.Invalidate();
            binding = null;
            decision = null;
            selectedAction = null;
            cleanupDraft.Clear();
            cleanupCursor = 0;
            ready = false;
            submissionQueued = false;
            if (conceal)
            {
                revealedOwner = null;
                revealedMatch = null;
            }
        }

        private bool NeedsReveal => decision.PrivateCardsVisible && host.RequiresPassControl &&
            (revealedOwner != decision.PlayerId || revealedMatch != decision.Context.MatchId ||
             !host.IsPassControlAcknowledged(decision));

        public bool IsHandRevealed(PresentationDecisionBinding expected)
            => IsCurrent(expected) && decision.PrivateCardsVisible && !NeedsReveal;

        public bool RequiresReveal(PresentationDecisionBinding expected)
            => IsCurrent(expected) && NeedsReveal;

        // Historical snapshot must be discarded immediately when binding is stale.
        public ReleaseSceneDecisionView GetRevealedDecision(PresentationDecisionBinding expected)
            => IsHandRevealed(expected) ? decision : null;

        public int? SelectedActionIndex(PresentationDecisionBinding expected)
            => IsHandRevealed(expected) ? selectedAction : null;

        public IReadOnlyList<int> CleanupSelection(PresentationDecisionBinding expected)
            => Array.AsReadOnly(IsHandRevealed(expected) ? cleanupDraft.ToArray() : Array.Empty<int>());

        public int? CleanupFocusedCardId(PresentationDecisionBinding expected)
            => IsHandRevealed(expected) && cleanupCursor < decision.EligibleCleanupCardIds.Count
                ? (int?)decision.EligibleCleanupCardIds[cleanupCursor] : null;

        public bool IsSelectionReady(PresentationDecisionBinding expected)
            => IsHandRevealed(expected) && ready;

        private bool Pointer(PresentationDecisionBinding expected, Mouse mouse)
            => IsCurrent(expected) && host.CanUsePointer(decision, mouse);

        public bool CanUseRevealedPointer(PresentationDecisionBinding expected, Mouse mouse)
            => Pointer(expected, mouse) && IsHandRevealed(expected) && !submissionQueued;

        public bool IsSubmissionQueued(PresentationDecisionBinding expected)
            => IsCurrent(expected) && submissionQueued;

        private bool Reveal()
        {
            if (submissionQueued || !NeedsReveal || !host.TryClearSelection(decision) ||
                !host.TryAcknowledgePassControl(decision)) return false;
            revealedOwner = decision.PlayerId;
            revealedMatch = decision.Context.MatchId;
            return true;
        }

        public bool TryRevealPointer(PresentationDecisionBinding expected, Mouse mouse)
            => Pointer(expected, mouse) && Reveal();

        private static bool DedicatedReaction(GameCommandType type)
            => type == GameCommandType.ConfirmReactionReadiness ||
                type == GameCommandType.ClaimReaction || type == GameCommandType.DeclineReaction;

        public IReadOnlyList<GameCommandType> ReactionControls(PresentationDecisionBinding expected)
            => Array.AsReadOnly(IsCurrent(expected) && !NeedsReveal
                ? decision.Actions.Where(a => DedicatedReaction(a.Type)).Select(a => a.Type).Distinct().ToArray()
                : Array.Empty<GameCommandType>());

        private bool ClearStaged()
        {
            if (submissionQueued) return false;
            ready = false;
            selectedAction = null;
            cleanupDraft.Clear();
            return host.TryClearSelection(decision);
        }

        private bool StageAction(int index)
        {
            if (!ClearStaged()) return false;
            if (decision.RequiredCleanupDiscardCount.HasValue) return false;
            var offered = decision.Actions.FirstOrDefault(a => a.Index == index &&
                !DedicatedReaction(a.Type) && a.Type != GameCommandType.ResolveMandatoryCleanup);
            if (offered == null || !host.TrySelectAction(decision, offered.Index)) return false;
            selectedAction = offered.Index;
            ready = true;
            return true;
        }

        public bool TrySelectPointerAction(PresentationDecisionBinding expected, int actionIndex, Mouse mouse)
            => Pointer(expected, mouse) && IsHandRevealed(expected) && StageAction(actionIndex);

        // Only unique one-card actions can be selected by identity alone.
        // Attack chains/tier substitutions and reaction choices use exact legal action indices.
        public bool TrySelectPointerCard(PresentationDecisionBinding expected, PresentationCardIdentity card,
            GameCommandType type, Mouse mouse)
        {
            if (!Pointer(expected, mouse) || !IsHandRevealed(expected)) return false;
            if (!ClearStaged()) return false;
            if (!card.IsValid || card.MatchId != decision.Context.MatchId ||
                DedicatedReaction(type) || type == GameCommandType.DeclareAttackSequence ||
                type == GameCommandType.SelectReactionChoice || type == GameCommandType.ResolveMandatoryCleanup)
                return false;
            var matches = decision.Actions.Where(a => a.Type == type &&
                a.CardInstanceId == card.InstanceId && a.AttackSelections.Count == 0 &&
                !a.ReactionChoice.HasValue).Take(2).ToArray();
            return matches.Length == 1 && StageAction(matches[0].Index);
        }

        private bool SetCleanup(IReadOnlyList<int> ids)
        {
            if (!ClearStaged()) return false;
            if (!decision.RequiredCleanupDiscardCount.HasValue || ids == null ||
                ids.Count > decision.RequiredCleanupDiscardCount.Value ||
                ids.Distinct().Count() != ids.Count ||
                ids.Any(id => !decision.EligibleCleanupCardIds.Contains(id))) return false;

            cleanupDraft.AddRange(ids);
            if (ids.Count < decision.RequiredCleanupDiscardCount.Value) return true;
            ready = host.TrySelectMandatoryCleanup(decision, cleanupDraft.ToArray());
            return ready;
        }

        public bool TrySetPointerCleanup(PresentationDecisionBinding expected,
            IReadOnlyList<PresentationCardIdentity> cards, Mouse mouse)
        {
            if (!Pointer(expected, mouse) || !IsHandRevealed(expected)) return false;
            if (cards == null || cards.Any(c => !c.IsValid || c.MatchId != decision.Context.MatchId))
            {
                ClearStaged();
                return false;
            }
            return SetCleanup(cards.Select(c => c.InstanceId).ToArray());
        }

        public bool TryClearPointerSelection(PresentationDecisionBinding expected, Mouse mouse)
            => Pointer(expected, mouse) && IsHandRevealed(expected) && ClearStaged();

        // The host reads actual enrolled navigation edges. Keyboard/gamepad
        // confirmation and dedicated reactions remain in UnityLocalInputAdapter.
        // Poll once per frame after Synchronize, before rendering.
        public ReleaseSceneNavigation PollNavigation(PresentationDecisionBinding expected)
        {
            if (!IsCurrent(expected) || submissionQueued) return ReleaseSceneNavigation.None;
            var nav = host.ReadNavigation(decision);
            if (nav == ReleaseSceneNavigation.None) return nav;
            if (NeedsReveal)
            {
                if (nav == ReleaseSceneNavigation.Toggle) Reveal();
                return nav;
            }
            if (!IsHandRevealed(expected)) return nav;
            if (decision.RequiredCleanupDiscardCount.HasValue)
            {
                var eligible = decision.EligibleCleanupCardIds;
                if (nav == ReleaseSceneNavigation.Toggle)
                {
                    if (decision.RequiredCleanupDiscardCount.Value == 0)
                        SetCleanup(Array.Empty<int>());
                    else if (cleanupCursor < eligible.Count)
                    {
                        var draft = cleanupDraft.ToList();
                        int id = eligible[cleanupCursor];
                        if (draft.Contains(id)) draft.Remove(id);
                        else if (draft.Count < decision.RequiredCleanupDiscardCount.Value) draft.Add(id);
                        SetCleanup(draft);
                    }
                }
                else if (eligible.Count > 0)
                    cleanupCursor = Math.Max(0, Math.Min(eligible.Count - 1,
                        cleanupCursor + (nav == ReleaseSceneNavigation.Next ? 1 : -1)));
                return nav;
            }

            var actions = decision.Actions.Where(a => !DedicatedReaction(a.Type)).ToArray();
            if (actions.Length > 0 && nav != ReleaseSceneNavigation.Toggle)
            {
                int position = Array.FindIndex(actions, a => a.Index == selectedAction);
                position = Math.Max(0, Math.Min(actions.Length - 1,
                    position + (nav == ReleaseSceneNavigation.Next ? 1 : -1)));
                StageAction(actions[position].Index);
            }
            return nav;
        }

        public bool TryQueuePointerConfirmation(PresentationDecisionBinding expected, Mouse mouse)
        {
            if (!Pointer(expected, mouse) || !IsSelectionReady(expected) ||
                !host.TryQueuePointerConfirmation(decision, mouse)) return false;
            ready = false;
            submissionQueued = true;
            return true;
        }

        public bool TryQueuePointerReaction(PresentationDecisionBinding expected, GameCommandType type, Mouse mouse)
        {
            if (submissionQueued || !Pointer(expected, mouse) || !ReactionControls(expected).Contains(type) ||
                !host.TryQueuePointerReaction(decision, mouse, type)) return false;
            ready = false;
            submissionQueued = true;
            return true;
        }
    }
}
