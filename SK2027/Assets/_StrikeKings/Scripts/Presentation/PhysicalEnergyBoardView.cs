using System.Collections.Generic;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;

namespace StrikeKings.Presentation
{
    // Passive board consumer. Reads the latest already-captured public frame;
    // never polls the event cursor, ticks the host, claims input or mutates rules.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(0)]
    public sealed class PhysicalEnergyBoardView : MonoBehaviour
    {
        [SerializeField] private PresentationLifecycleDriver driver;
        [SerializeField] private TabletopLayout layout;
        [SerializeField] private PhysicalCardView cardPrefab;
        [SerializeField] private bool renderPublicZones;
        [SerializeField] private bool renderAuthorizedPrivateHand;
        private readonly PhysicalPrivateHandViews privateHand = new PhysicalPrivateHandViews();
        private TabletopLayout observedCameraLayout;
        private bool privateHandCovered;
        private readonly PhysicalPublicBoardZones publicZones = new PhysicalPublicBoardZones();
        private bool publicZonesApplied;

        private sealed class Entry
        {
            internal PhysicalCardView View;
            internal PhysicalCardBinding Binding;
        }

        private readonly Dictionary<PresentationCardIdentity, Entry> cards =
            new Dictionary<PresentationCardIdentity, Entry>();
        private PresentationLifetimeToken generation;
        private PresentationFrame applied;

        private bool Ready => isActiveAndEnabled && driver != null && layout != null &&
            layout.isActiveAndEnabled && layout.IsConfigured && cardPrefab != null && cardPrefab.enabled;

        // Historical application is not current after the driver advances.
        public PresentationFrame AppliedFrame => Ready && driver.IsFrameCurrent(applied) ? applied : null;
        // Kept for existing consumers: counts identified public energy views,
        // including observed discarded energy, not anonymous visual placeholders.
        public int RenderedCardCount => AppliedFrame != null ? cards.Count : 0;
        public bool RendersPublicZones => renderPublicZones;
        public bool PublicZonesCurrent => renderPublicZones && publicZonesApplied && AppliedFrame != null;
        public int PublicZoneVisualCount => PublicZonesCurrent ? publicZones.VisualCount : 0;
        public bool RendersAuthorizedPrivateHand => renderAuthorizedPrivateHand;
        internal PresentationLifecycleDriver SourceDriver => driver;
        internal TabletopLayout SourceLayout => layout;
        internal bool AllowsActionControls => Ready && renderPublicZones &&
            renderAuthorizedPrivateHand && !privateHandCovered;
        // Synchronous privacy notification for other tabletop consumers.
        internal event System.Action PrivatePresentationInvalidating;

        private void RetirePrivateHand(bool force = false)
        {
            if (force || privateHand.Decision != null)
                PrivatePresentationInvalidating?.Invoke();
            privateHand.Clear();
        }
        public bool PrivateHandCurrent => PublicZonesCurrent && privateHand.Decision != null &&
            IsPrivateSourceCurrent(generation);
        public int PrivateHandVisualCount => PrivateHandCurrent ? privateHand.Count : 0;
        public TabletopAnchorRole? RevealedHandRole => PrivateHandCurrent ? privateHand.Role : null;
        public PresentationDecisionBinding RevealedHandDecision => PrivateHandCurrent ? privateHand.Decision : null;

        public bool TryGetPrivateHandCard(PresentationCardIdentity identity, out PhysicalCardView card)
        {
            card = null;
            return PrivateHandCurrent && privateHand.TryGet(identity, out card);
        }

        public void SetRenderAuthorizedPrivateHand(bool enabled)
        {
            if (renderAuthorizedPrivateHand == enabled) return;
            renderAuthorizedPrivateHand = enabled;
            ConcealPrivateHand();
            if (!enabled) DetachCameraObserver();
        }

        // Covers are presentation-only and deliberately persist until an
        // explicit uncover. They do not pause or alter the host decision.
        public void SetPrivateHandCovered(bool covered)
        {
            if (privateHandCovered == covered) return;
            privateHandCovered = covered;
            ConcealPrivateHand();
        }

        // Explicit view-only cut for the owning screen, after host-authorized
        // reveal. Does not reveal, acknowledge pass-control or submit commands.
        public bool TryPrepareAuthorizedHandCamera(PresentationDecisionBinding expected)
        {
            if (!TryResolvePrivateHand(Ready ? driver.CurrentFrame : null, expected, false,
                out _, out _, out var pose)) return false;
            ConcealPrivateHand();
            return layout.TryApplyCameraPose(pose);
        }

        // Call synchronously before screen covers and camera transitions.
        // If the screen invalidates the driver's decision, later reconciliation
        // stays concealed. This method alone does not revoke host authorization.
        public void ConcealPrivateHand()
        {
            RetirePrivateHand(true);
            applied = null;
            publicZonesApplied = false;
        }

        private void ObserveCamera()
        {
            if (observedCameraLayout == layout) return;
            DetachCameraObserver();
            observedCameraLayout = layout;
            if (observedCameraLayout != null)
                observedCameraLayout.CameraPoseChanging += ConcealPrivateHand;
        }

        private void DetachCameraObserver()
        {
            if (observedCameraLayout != null)
                observedCameraLayout.CameraPoseChanging -= ConcealPrivateHand;
            observedCameraLayout = null;
        }

        // Explicit opt-in preserves Phase 13.3.3 energy-only scene behavior.
        // Inspector edits are also reconciled on the next captured frame.
        public void SetRenderPublicZones(bool enabled)
        {
            if (renderPublicZones == enabled) return;
            renderPublicZones = enabled;
            PrivatePresentationInvalidating?.Invoke();
            publicZonesApplied = false;
            applied = null;
            if (!enabled)
            {
                RetirePrivateHand();
                DetachCameraObserver();
                publicZones.Clear();
            }
        }

        public bool TryGetPublicZoneCard(TabletopAnchorRole role, int index, out PhysicalCardView card)
        {
            card = null;
            return PublicZonesCurrent && publicZones.TryGetCard(role, index, out card);
        }

        // Exact counts, not a count of capped visual deck/unknown-discard layers.
        public bool TryGetPublicZoneCount(TabletopAnchorRole role, out int count)
        {
            count = 0;
            if (!PublicZonesCurrent) return false;
            var board = applied.Board;
            switch (role)
            {
                case TabletopAnchorRole.SeatOneHand: count = board.PlayerOne.PublicState.HandCount; break;
                case TabletopAnchorRole.SeatTwoHand: count = board.PlayerTwo.PublicState.HandCount; break;
                case TabletopAnchorRole.SeatOneDeck: count = board.PlayerOne.PublicState.DeckCount; break;
                case TabletopAnchorRole.SeatTwoDeck: count = board.PlayerTwo.PublicState.DeckCount; break;
                case TabletopAnchorRole.SeatOneDiscard: count = board.PlayerOne.PublicState.DiscardCount; break;
                case TabletopAnchorRole.SeatTwoDiscard: count = board.PlayerTwo.PublicState.DiscardCount; break;
                case TabletopAnchorRole.SeatOneEnergy: count = board.PlayerOne.AvailableEnergy; break;
                case TabletopAnchorRole.SeatTwoEnergy: count = board.PlayerTwo.AvailableEnergy; break;
                case TabletopAnchorRole.SeatOneFighter:
                case TabletopAnchorRole.SeatTwoFighter: count = 1; break;
                default: return false;
            }
            return true;
        }

        public bool TryConfigure(PresentationLifecycleDriver source, TabletopLayout tabletop,
            PhysicalCardView prefab)
        {
            if (source == null || tabletop == null || !tabletop.IsConfigured || prefab == null ||
                !prefab.enabled || prefab.CurrentBinding != null || publicZones.Owns(prefab) || privateHand.Owns(prefab)) return false;
            foreach (var entry in cards.Values)
                if (entry.View == prefab) return false;
            ClearOwnedViews();
            driver = source;
            layout = tabletop;
            cardPrefab = prefab;
            return true;
        }

        private bool IsSourceCurrent(PresentationLifetimeToken token)
            => Ready && ReferenceEquals(token, generation) && driver.IsGenerationCurrent(token);

        // Exact decision, exact match and public count agreement, correct
        // physical seat camera, and the existing pass-control gate. Never use
        // active-turn ownership alone to decide whose hidden cards to reveal.
        private bool TryResolvePrivateHand(PresentationFrame frame, PresentationDecisionBinding expected,
            bool requireCamera, out ReleaseSceneDecisionView revealed, out TabletopAnchorRole role,
            out TabletopCameraPose pose)
        {
            revealed = null;
            role = default;
            pose = default;
            if (!renderPublicZones || !renderAuthorizedPrivateHand || privateHandCovered || !Ready || frame == null ||
                frame.Board.Status != MatchStatus.Active || expected == null ||
                !driver.IsFrameCurrent(frame) || !ReferenceEquals(expected, driver.CurrentDecision) ||
                expected.Lifetime.MatchId != frame.Board.MatchId) return false;
            var decision = driver.RevealedDecision(expected);
            if (decision == null || !decision.PrivateCardsVisible ||
                decision.Context.MatchId != frame.Board.MatchId || decision.PlayerId != expected.PlayerId ||
                decision.Self.PlayerId != expected.PlayerId) return false;
            int count;
            if (frame.Board.PlayerOne.PlayerId == expected.PlayerId)
            {
                role = TabletopAnchorRole.SeatOneHand;
                pose = TabletopCameraPose.SeatOne;
                count = frame.Board.PlayerOne.PublicState.HandCount;
            }
            else if (frame.Board.PlayerTwo.PlayerId == expected.PlayerId)
            {
                role = TabletopAnchorRole.SeatTwoHand;
                pose = TabletopCameraPose.SeatTwo;
                count = frame.Board.PlayerTwo.PublicState.HandCount;
            }
            else return false;

            if (decision.OwnHand.Count != count || decision.Self.HandCount != count ||
                (requireCamera && !layout.IsCameraAtPose(pose))) return false;
            revealed = decision;
            return true;
        }

        private bool IsPrivateSourceCurrent(PresentationLifetimeToken token)
            => IsSourceCurrent(token) && privateHand.Decision != null &&
                TryResolvePrivateHand(driver.CurrentFrame, privateHand.Decision, true,
                    out _, out var role, out _) && privateHand.Role == role;

        private void LateUpdate() => ReconcileNow();
        private void OnDisable() => ClearOwnedViews();
        private void OnApplicationFocus(bool focused) { if (!focused) ClearOwnedViews(); }

        public bool TryGetView(PresentationCardIdentity identity, out PhysicalCardView view)
        {
            view = null;
            if (AppliedFrame == null || !cards.TryGetValue(identity, out var entry) ||
                entry.View == null || !entry.View.IsCurrent(entry.Binding)) return false;
            view = entry.View;
            return true;
        }

        // May also be invoked by controlled integration tests after driver capture.
        // Re-running for the same frame is idempotent and does not consume events.
        public bool ReconcileNow()
        {
            var frame = Ready ? driver.CurrentFrame : null;
            if (frame == null)
            {
                ClearOwnedViews();
                return false;
            }

            if (!ReferenceEquals(generation, frame.Generation))
            {
                ClearOwnedViews();
                generation = frame.Generation;
            }

            // Both lists are authoritative membership observations. Discard
            // subset is restricted to previously observed public energy.
            applied = null;
            publicZonesApplied = false;
            if (renderPublicZones && renderAuthorizedPrivateHand) ObserveCamera();
            else DetachCameraObserver();

            var expected = driver.CurrentDecision;
            bool showPrivate = TryResolvePrivateHand(frame, expected, true,
                out var revealed, out var handRole, out _);
            if (!showPrivate || !ReferenceEquals(privateHand.Decision, expected) ||
                privateHand.Role != handRole)
                RetirePrivateHand();

            if (!renderPublicZones) publicZones.Clear();
            else
            {
                // Remove the anonymous slots only for the exact revealed seat
                // before creating its private faces. Opposing hand stays anonymous.
                if (!publicZones.Apply(frame, layout, cardPrefab, transform, IsSourceCurrent,
                    showPrivate ? (TabletopAnchorRole?)handRole : null))
                {
                    ClearOwnedViews();
                    return false;
                }
                if (showPrivate && !privateHand.Apply(frame, expected, revealed.OwnHand,
                    handRole, layout, cardPrefab, transform, IsPrivateSourceCurrent))
                {
                    // Invalid input/binding: fail closed and restore anonymous backs.
                    RetirePrivateHand();
                    if (!publicZones.Apply(frame, layout, cardPrefab, transform, IsSourceCurrent))
                    {
                        ClearOwnedViews();
                        return false;
                    }
                }
            }
            var desired = new HashSet<PresentationCardIdentity>();
            var board = frame.Board;
            if (!ApplyGroup(frame, board.PlayerOne.EnergyCards, TabletopAnchorRole.SeatOneEnergy, false, desired) ||
                !ApplyGroup(frame, board.PlayerTwo.EnergyCards, TabletopAnchorRole.SeatTwoEnergy, false, desired) ||
                !ApplyGroup(frame, board.PlayerOne.ObservedDiscardEnergyCards,
                    TabletopAnchorRole.SeatOneDiscard, true, desired,
                    renderPublicZones ? PhysicalPublicBoardZones.AnonymousDiscardCount(board.PlayerOne) : 0) ||
                !ApplyGroup(frame, board.PlayerTwo.ObservedDiscardEnergyCards,
                    TabletopAnchorRole.SeatTwoDiscard, true, desired,
                    renderPublicZones ? PhysicalPublicBoardZones.AnonymousDiscardCount(board.PlayerTwo) : 0) ||
                !driver.IsFrameCurrent(frame))
            {
                ClearOwnedViews();
                return false;
            }

            var obsolete = new List<PresentationCardIdentity>();
            foreach (var pair in cards)
                if (!desired.Contains(pair.Key)) obsolete.Add(pair.Key);
            foreach (var identity in obsolete)
            {
                Retire(cards[identity]);
                cards.Remove(identity);
            }

            // If authorization changed during a visual operation, do not
            // publish retained private face bindings.
            if (privateHand.Decision != null && !IsPrivateSourceCurrent(frame.Generation))
            {
                RetirePrivateHand();
                if (renderPublicZones && !publicZones.Apply(frame, layout, cardPrefab, transform, IsSourceCurrent))
                {
                    ClearOwnedViews();
                    return false;
                }
            }
            applied = frame;
            publicZonesApplied = renderPublicZones;
            return true;
        }

        private bool ApplyGroup(PresentationFrame frame, IReadOnlyList<PresentationEnergyCard> group,
            TabletopAnchorRole role, bool discard, HashSet<PresentationCardIdentity> desired, int anonymousBase = 0)
        {
            if (!layout.TryGetAnchor(role, out _)) return false;
            for (int i = 0; i < group.Count; i++)
            {
                var card = group[i];
                if (card == null || card.Identity.MatchId != frame.Board.MatchId ||
                    !desired.Add(card.Identity)) return false;

                if (!cards.TryGetValue(card.Identity, out var entry) ||
                    entry.View == null || !entry.View.IsCurrent(entry.Binding))
                {
                    if (entry != null)
                    {
                        Retire(entry);
                        cards.Remove(card.Identity);
                    }
                    var instance = Instantiate(cardPrefab, transform);
                    instance.gameObject.name = "Public Energy Card";
                    // The prefab is normally active but has invisible geometry.
                    instance.gameObject.SetActive(true);
                    string label = string.IsNullOrWhiteSpace(card.DisplayName) ? "Energy" : card.DisplayName;
                    var binding = instance.TryBindRuntimeFace(frame.Generation, card.Identity, label, IsSourceCurrent);
                    entry = new Entry { View = instance, Binding = binding };
                    cards.Add(card.Identity, entry);
                    if (binding == null) return false;
                }

                // Retain the same view and binding on a confirmed transfer.
                bool placed = discard
                    ? entry.View.TryPlaceInDiscardStack(entry.Binding, layout, role, anonymousBase + i, anonymousBase + group.Count)
                    : entry.View.TryPlaceInRow(entry.Binding, layout, role, i, group.Count);
                if (!placed) return false;
            }
            return true;
        }

        // Owned by this consumer even after the visual has been reparented to
        // a different physical anchor. Never touch unrelated scene cards.
        public void ClearOwnedViews()
        {
            applied = null;
            publicZonesApplied = false;
            RetirePrivateHand(true);
            DetachCameraObserver();
            publicZones.Clear();
            generation = null;
            foreach (var entry in cards.Values) Retire(entry);
            cards.Clear();
        }

        private static void Retire(Entry entry)
        {
            if (entry == null || entry.View == null) return;
            entry.View.Clear();
            entry.View.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(entry.View.gameObject);
            else DestroyImmediate(entry.View.gameObject);
        }
    }
}
