using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StrikeKings.Presentation
{
    public enum PhysicalCardFace { Unbound, Concealed, RuntimeFace, CatalogFace }

    // A binding token carries no private card ID, text, or command authority.
    public sealed class PhysicalCardBinding
    {
        public PresentationLifetimeToken SourceGeneration { get; }
        internal PhysicalCardBinding(PresentationLifetimeToken generation)
        {
            SourceGeneration = generation;
        }
    }

    // One passive, reusable visual. The caller supplies authoritative public
    // data or already-revealed private data and a current authorization guard.
    // This view never reads a player hand, calculates a rule or dispatches input.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]
    public sealed class PhysicalCardView : MonoBehaviour
    {
        [SerializeField] private GameObject geometry;
        [SerializeField] private GameObject front;
        [SerializeField] private GameObject back;
        [SerializeField] private TextMesh title;
        private PhysicalCardBinding binding;
        private Func<PresentationLifetimeToken, bool> authorized;
        private PhysicalCardFace face;
        private PresentationCardIdentity? identity;
        private string catalogId;
        private PresentationInteractionState feedbackState;
        private bool feedbackFocused;
        private bool feedbackApplied;
        private Vector3 feedbackBasePosition;
        private bool publicMotionApplied;
        private Vector3 publicMotionBasePosition;
        private Renderer feedbackRenderer;
        private MaterialPropertyBlock originalBlock;
        private BoxCollider handHitBox;
        private ReleasePointerControl handPointer;

        public PresentationInteractionState InteractionState => CurrentBinding != null
            ? feedbackState : PresentationInteractionState.Unavailable;
        public bool InteractionFocused => CurrentBinding != null && feedbackFocused;
        public bool HandHitTargetEnabled => CurrentBinding != null && handHitBox != null && handHitBox.enabled;

        public PhysicalCardBinding CurrentBinding => IsCurrent(binding) ? binding : null;
        public PhysicalCardFace Face => CurrentBinding != null ? face : PhysicalCardFace.Unbound;

        private bool Configured => geometry != null && front != null && back != null && title != null &&
            geometry.transform != transform && geometry.transform.IsChildOf(transform) &&
            front != back && front.transform != geometry.transform && back.transform != geometry.transform &&
            front.transform.IsChildOf(geometry.transform) && back.transform.IsChildOf(geometry.transform) &&
            !front.transform.IsChildOf(back.transform) && !back.transform.IsChildOf(front.transform) &&
            title.transform.IsChildOf(front.transform);

        // Editor factory / prefab setup. A live binding cannot survive a change
        // in its renderer hierarchy. Invalid configuration leaves it intact.
        public bool TryConfigure(GameObject cardGeometry, GameObject cardFront, GameObject cardBack,
            TextMesh cardTitle)
        {
            if (cardGeometry == null || cardFront == null || cardBack == null || cardTitle == null ||
                cardGeometry.transform == transform || !cardGeometry.transform.IsChildOf(transform) ||
                cardFront == cardBack || cardFront == cardGeometry || cardBack == cardGeometry ||
                !cardFront.transform.IsChildOf(cardGeometry.transform) ||
                !cardBack.transform.IsChildOf(cardGeometry.transform) ||
                cardFront.transform.IsChildOf(cardBack.transform) ||
                cardBack.transform.IsChildOf(cardFront.transform) ||
                !cardTitle.transform.IsChildOf(cardFront.transform)) return false;
            Clear();
            geometry = cardGeometry;
            front = cardFront;
            back = cardBack;
            title = cardTitle;
            Clear();
            return true;
        }

        private void OnEnable() => Clear();
        private void OnDisable() => Clear();
        private void OnApplicationFocus(bool focused) { if (!focused) Clear(); }
        private void LateUpdate() => RefreshAuthorization();

        private static bool Check(PresentationLifetimeToken generation,
            Func<PresentationLifetimeToken, bool> guard)
        {
            if (generation == null || guard == null) return false;
            // Fail closed if the underlying view owner is no longer available.
            try { return guard(generation); }
            catch (Exception) { return false; }
        }

        public bool IsCurrent(PhysicalCardBinding expected)
            => isActiveAndEnabled && Configured && expected != null &&
                ReferenceEquals(binding, expected) && Check(expected.SourceGeneration, authorized);

        // An owner should also clear immediately on handoff before moving the
        // camera. LateUpdate is a safety net, not the screen's privacy policy.
        public bool RefreshAuthorization()
        {
            if (binding == null) return false;
            if (IsCurrent(binding)) return true;
            Clear();
            return false;
        }

        public PhysicalCardBinding TryBindRuntimeFace(PresentationLifetimeToken generation,
            PresentationCardIdentity card, string displayName,
            Func<PresentationLifetimeToken, bool> guard)
        {
            if (!card.IsValid || generation == null || generation.MatchId != card.MatchId ||
                string.IsNullOrWhiteSpace(displayName)) return null;
            return Bind(generation, PhysicalCardFace.RuntimeFace, card, null, displayName, guard);
        }

        // Binder and public fighter cards use catalog IDs, never fabricated
        // runtime identities. The generation may be pre-match (null MatchId).
        public PhysicalCardBinding TryBindCatalogFace(PresentationLifetimeToken generation,
            string cardId, string displayName, Func<PresentationLifetimeToken, bool> guard)
        {
            if (string.IsNullOrWhiteSpace(cardId) || string.IsNullOrWhiteSpace(displayName)) return null;
            return Bind(generation, PhysicalCardFace.CatalogFace, null, cardId, displayName, guard);
        }

        // Concealed cards are anonymous: no hidden identity or title accepted.
        public PhysicalCardBinding TryBindConcealed(PresentationLifetimeToken generation,
            Func<PresentationLifetimeToken, bool> guard)
            => Bind(generation, PhysicalCardFace.Concealed, null, null, null, guard);

        private PhysicalCardBinding Bind(PresentationLifetimeToken generation, PhysicalCardFace next,
            PresentationCardIdentity? card, string id, string displayName,
            Func<PresentationLifetimeToken, bool> guard)
        {
            if (!isActiveAndEnabled || !Configured || !Check(generation, guard)) return null;
            Clear();
            binding = new PhysicalCardBinding(generation);
            authorized = guard;
            identity = card;
            catalogId = id;
            face = next;
            bool known = next != PhysicalCardFace.Concealed;
            title.text = known ? displayName : string.Empty;
            front.SetActive(known);
            back.SetActive(!known);
            geometry.SetActive(true);
            return binding;
        }

        public PresentationCardIdentity? RuntimeIdentity(PhysicalCardBinding expected)
            => IsCurrent(expected) && face == PhysicalCardFace.RuntimeFace ? identity : null;

        public string CatalogId(PhysicalCardBinding expected)
            => IsCurrent(expected) && face == PhysicalCardFace.CatalogFace ? catalogId : null;

        public string DisplayName(PhysicalCardBinding expected)
            => IsCurrent(expected) && (face == PhysicalCardFace.RuntimeFace ||
                face == PhysicalCardFace.CatalogFace) ? title.text : null;

        public bool TryClear(PhysicalCardBinding expected)
        {
            if (expected == null || !ReferenceEquals(expected, binding)) return false;
            Clear();
            return true;
        }

        public void Clear()
        {
            ClearPublicMotion();
            ClearInteractionFeedback();
            binding = null;
            authorized = null;
            identity = null;
            catalogId = null;
            face = PhysicalCardFace.Unbound;
            // Remove private contents, not only the renderer's visibility.
            if (title != null) title.text = string.Empty;
            if (front != null) front.SetActive(false);
            if (back != null) back.SetActive(false);
            if (geometry != null && geometry.transform != transform) geometry.SetActive(false);
        }

        // Public-board-only animation: offset the mesh, never its authoritative
        // root, parent, binding, hit target, or destination.
        internal bool TrySetPublicMotion(PhysicalCardBinding expected, Vector3 worldOffset)
        {
            if (!IsCurrent(expected) || face != PhysicalCardFace.RuntimeFace ||
                feedbackApplied || HandHitTargetEnabled) return false;
            if (!publicMotionApplied)
            {
                publicMotionBasePosition = geometry.transform.localPosition;
                publicMotionApplied = true;
            }
            geometry.transform.localPosition = publicMotionBasePosition +
                geometry.transform.parent.InverseTransformVector(worldOffset);
            return true;
        }

        internal bool TryClearPublicMotion(PhysicalCardBinding expected)
        {
            if (expected == null || !ReferenceEquals(expected, binding)) return false;
            ClearPublicMotion();
            return true;
        }

        private void ClearPublicMotion()
        {
            if (publicMotionApplied && geometry != null)
                geometry.transform.localPosition = publicMotionBasePosition;
            publicMotionApplied = false;
        }

        // Feedback is a visual hint only. The optional hit target exists
        // exclusively for an authorized hand view and delegates to the owner.
        internal bool TrySetHandInteraction(PhysicalCardBinding expected,
            PresentationInteractionState state, bool focused, Action<Mouse> click)
        {
            if (!IsCurrent(expected) || face != PhysicalCardFace.RuntimeFace ||
                (state != PresentationInteractionState.Unavailable &&
                 state != PresentationInteractionState.Default &&
                 state != PresentationInteractionState.Selectable &&
                 state != PresentationInteractionState.Selected &&
                 state != PresentationInteractionState.Resolving)) return false;

            ClearPublicMotion();
            if (!feedbackApplied)
            {
                feedbackBasePosition = geometry.transform.localPosition;
                feedbackApplied = true;
                feedbackRenderer = geometry.transform.Find("Card Body")?.GetComponent<Renderer>();
                if (feedbackRenderer != null)
                {
                    originalBlock = new MaterialPropertyBlock();
                    feedbackRenderer.GetPropertyBlock(originalBlock);
                }
            }

            feedbackState = state;
            feedbackFocused = focused;
            float lift = state == PresentationInteractionState.Selected ? 0.12f :
                state == PresentationInteractionState.Selectable ? 0.025f : 0f;
            if (focused) lift += 0.045f;
            geometry.transform.localPosition = feedbackBasePosition + Vector3.up * lift;
            ApplyFeedbackColor(state, focused);

            bool clickable = click != null && (state == PresentationInteractionState.Selectable ||
                state == PresentationInteractionState.Selected);
            if (clickable)
            {
                if (handHitBox == null)
                {
                    handHitBox = gameObject.AddComponent<BoxCollider>();
                    handHitBox.isTrigger = true;
                    handHitBox.size = new Vector3(TabletopLayoutDefinition.CardFootprint.x,
                        0.08f, TabletopLayoutDefinition.CardFootprint.y);
                }
                handHitBox.center = feedbackBasePosition + Vector3.up * (lift + 0.04f);
                if (handPointer == null) handPointer = gameObject.AddComponent<ReleasePointerControl>();
                handPointer.Click = click;
                handPointer.enabled = true;
                handHitBox.enabled = true;
            }
            else DisableHitTarget();
            return true;
        }

        private void ApplyFeedbackColor(PresentationInteractionState state, bool focused)
        {
            if (feedbackRenderer == null || feedbackRenderer.sharedMaterial == null) return;
            feedbackRenderer.SetPropertyBlock(originalBlock);
            if (state != PresentationInteractionState.Selectable &&
                state != PresentationInteractionState.Selected && !focused) return;
            var material = feedbackRenderer.sharedMaterial;
            var block = new MaterialPropertyBlock();
            feedbackRenderer.GetPropertyBlock(block);
            var color = state == PresentationInteractionState.Selected
                ? new Color(1f, 0.65f, 0.13f) : focused
                    ? new Color(0.95f, 0.95f, 0.95f) : new Color(0.13f, 0.7f, 0.9f);
            if (material.HasProperty("_BaseColor")) block.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) block.SetColor("_Color", color);
            feedbackRenderer.SetPropertyBlock(block);
        }

        private void DisableHitTarget()
        {
            if (handHitBox != null) handHitBox.enabled = false;
            if (handPointer != null)
            {
                handPointer.Click = null;
                handPointer.enabled = false;
            }
        }

        // Exact-token clearing for a retired interaction presenter; never
        // mutate a newly rebound card using a stale input callback.
        internal bool TryClearHandInteraction(PhysicalCardBinding expected)
        {
            if (expected == null || !ReferenceEquals(expected, binding)) return false;
            ClearInteractionFeedback();
            return true;
        }

        private void ClearInteractionFeedback()
        {
            DisableHitTarget();
            if (feedbackApplied && geometry != null)
                geometry.transform.localPosition = feedbackBasePosition;
            if (feedbackRenderer != null) feedbackRenderer.SetPropertyBlock(originalBlock);
            feedbackApplied = false;
            feedbackRenderer = null;
            originalBlock = null;
            feedbackFocused = false;
            feedbackState = PresentationInteractionState.Unavailable;
        }

        public bool TryPlaceAtAnchor(PhysicalCardBinding expected, TabletopLayout layout,
            TabletopAnchorRole role)
            => TryPlace(expected, layout, role, Vector3.zero);

        public bool TryPlaceInRow(PhysicalCardBinding expected, TabletopLayout layout,
            TabletopAnchorRole role, int index, int count)
            => PhysicalCardPlacement.TryGetRowOffset(role, index, count, out var offset) &&
                TryPlace(expected, layout, role, offset);

        // Visual stack of the observed subset, not authoritative pile order.
        public bool TryPlaceInDiscardStack(PhysicalCardBinding expected, TabletopLayout layout,
            TabletopAnchorRole role, int index, int count)
        {
            if (role != TabletopAnchorRole.SeatOneDiscard && role != TabletopAnchorRole.SeatTwoDiscard)
                return false;
            return TryPlaceInPile(expected, layout, role, index, count);
        }

        // Deck/discard stack thickness is a visual approximation, not the
        // authoritative pile order or a maximum gameplay card count.
        public bool TryPlaceInPile(PhysicalCardBinding expected, TabletopLayout layout,
            TabletopAnchorRole role, int index, int count)
        {
            if ((role != TabletopAnchorRole.SeatOneDeck && role != TabletopAnchorRole.SeatTwoDeck &&
                 role != TabletopAnchorRole.SeatOneDiscard && role != TabletopAnchorRole.SeatTwoDiscard) ||
                count <= 0 || index < 0 || index >= count) return false;
            float step = count == 1 ? 0f : Mathf.Min(PhysicalCardPlacement.CardThickness,
                0.15f / (count - 1));
            return TryPlace(expected, layout, role, new Vector3(0, index * step, 0));
        }

        private bool TryPlace(PhysicalCardBinding expected, TabletopLayout layout,
            TabletopAnchorRole role, Vector3 offset)
        {
            if (!IsCurrent(expected) || layout == null || role == TabletopAnchorRole.Dice ||
                !layout.TryGetAnchor(role, out var anchor) || anchor == transform ||
                anchor.IsChildOf(transform)) return false;
            transform.SetParent(anchor, false);
            transform.localPosition = offset;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            return true;
        }
    }
}
