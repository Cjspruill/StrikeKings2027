using System;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace StrikeKings.Presentation
{
    // Exact seat + page authorization. A page replacement or a canceled
    // selection makes every captured callback obsolete.
    public sealed class FighterBinderSelection
    {
        public int Seat { get; }
        public FighterBinderPageBinding Page { get; }
        internal PresentationLifetimeToken SeatToken { get; }
        internal FighterBinderSelection(int seat, FighterBinderPageBinding page,
            PresentationLifetimeToken token)
        {
            Seat = seat;
            Page = page;
            SeatToken = token;
        }
    }

    public sealed class FighterBinderCandidate
    {
        public FighterBinderSelection Selection { get; }
        public int Slot { get; }
        public string FighterId { get; }
        public string DisplayName { get; }
        internal FighterBinderCandidate(FighterBinderSelection selection, int slot,
            string id, string name)
        {
            Selection = selection;
            Slot = slot;
            FighterId = id;
            DisplayName = name;
        }
    }

    public sealed partial class TabletopFighterBinderView
    {
        private FighterBinderSelection selection;
        private FighterBinderCandidate candidate;
        private int focusedSlot = -1;
        private int lastInteractionFrame = -1;
        private GameObject selectionCanvas;
        private readonly BoxCollider[] slotColliders = new BoxCollider[FighterBinderPageLayout.SlotsPerPage];
        private readonly ReleasePointerControl[] slotPointers = new ReleasePointerControl[FighterBinderPageLayout.SlotsPerPage];

        private bool SelectionCurrent => selection != null && Current &&
            ReferenceEquals(selection.Page, binding) &&
            composition.IsFighterSeatCurrent(binding.FrontEnd, selection.SeatToken);
        public FighterBinderSelection CurrentSelection => SelectionCurrent ? selection : null;
        public FighterBinderCandidate CurrentCandidate => SelectionCurrent ? candidate : null;
        public int FocusedSlot => SelectionCurrent ? focusedSlot : -1;
        public int LastInteractionFrame => lastInteractionFrame;
        public Canvas SelectionCanvas => SelectionCurrent && selectionCanvas != null
            ? selectionCanvas.GetComponent<Canvas>() : null;

        private static bool SelectionDevice(InputDevice device) => ReleaseShellInput.IsConnected(device) &&
            (device is Mouse || device is Keyboard || device is Gamepad);

        // The menu supplies the seat explicitly. No default ID is committed.
        public bool TryBeginSelection(TabletopFrontEndBinding expected, int seat, InputDevice device)
        {
            if (expected == null || (seat != 0 && seat != 1) || !SelectionDevice(device) ||
                !RefreshNow() || !ReferenceEquals(expected, binding.FrontEnd) || SelectionCurrent) return false;
            return BeginSelection(seat, -1);
        }

        private bool BeginSelection(int seat, int initialSlot)
        {
            if (!Current || selection != null) return false;
            var token = composition.BindFighterSeat(binding.FrontEnd, seat);
            if (token == null) return false;
            selection = new FighterBinderSelection(seat, binding, token);
            candidate = null;
            focusedSlot = initialSlot >= 0 && binding.FighterAt(initialSlot) != null
                ? initialSlot : FirstOccupiedSlot();
            if (focusedSlot < 0) { EndSelection(); return false; }
            var captured = selection;
            for (int i = 0; i < pockets.Length; i++)
            {
                if (binding.FighterAt(i) == null || pockets[i] == null) continue;
                int slot = i;
                // A pocket-specific pointer collider, never a runtime hand
                // hitbox. It sits above the passive page scroll collider.
                if (slotColliders[i] == null)
                {
                    slotColliders[i] = pockets[i].gameObject.AddComponent<BoxCollider>();
                    slotColliders[i].center = new Vector3(0, 0.12f, 0);
                    slotColliders[i].size = new Vector3(0.83f, 0.07f, 1.12f);
                }
                if (slotPointers[i] == null)
                    slotPointers[i] = pockets[i].gameObject.AddComponent<ReleasePointerControl>();
                slotPointers[i].Click = mouse => TrySelectSlot(captured, slot, mouse);
                slotPointers[i].enabled = true;
                slotColliders[i].enabled = true;
            }
            lastInteractionFrame = Time.frameCount;
            UpdatePocketFeedback();
            if (!BuildSelectionCanvas()) { EndSelection(); return false; }
            return true;
        }

        private int FirstOccupiedSlot()
        {
            for (int i = 0; i < pockets.Length; i++)
                if (binding.FighterAt(i) != null) return i;
            return -1;
        }

        public bool TrySelectSlot(FighterBinderSelection expected, int slot, InputDevice device)
        {
            if (!SelectionDevice(device) || expected == null || !RefreshNow() ||
                !ReferenceEquals(expected, CurrentSelection) || !TryGetCard(expected.Page, slot, out _)) return false;
            var fighter = expected.Page.FighterAt(slot);
            if (fighter == null) return false;
            focusedSlot = slot;
            candidate = new FighterBinderCandidate(expected, slot, fighter.FighterId, fighter.DisplayName);
            lastInteractionFrame = Time.frameCount;
            UpdatePocketFeedback();
            if (!BuildSelectionCanvas()) { EndSelection(); return false; }
            return true;
        }

        // Only this method crosses the existing strict confirmation boundary.
        // Both the seat/page descriptor and the exact staged candidate must
        // still be current. A click on a card alone never commits.
        public bool TryConfirmSelection(FighterBinderSelection expected, FighterBinderCandidate chosen,
            InputDevice device)
        {
            if (!SelectionDevice(device) || expected == null || chosen == null || !RefreshNow() ||
                !ReferenceEquals(expected, CurrentSelection) || !ReferenceEquals(chosen, candidate) ||
                !ReferenceEquals(chosen.Selection, expected) ||
                !TryGetCard(expected.Page, chosen.Slot, out _)) return false;
            var fighter = expected.Page.FighterAt(chosen.Slot);
            if (fighter == null || !string.Equals(fighter.FighterId, chosen.FighterId, StringComparison.Ordinal))
                return false;
            bool accepted = composition.TryConfirmFighter(expected.Page.FrontEnd, expected.SeatToken,
                expected.Seat, chosen.FighterId);
            if (!accepted) return false;
            lastInteractionFrame = Time.frameCount;
            EndSelection();
            RefreshNow();
            return true;
        }

        public bool TryCancelSelection(FighterBinderSelection expected, InputDevice device)
        {
            if (expected == null || !SelectionDevice(device) ||
                !ReferenceEquals(expected, CurrentSelection)) return false;
            lastInteractionFrame = Time.frameCount;
            EndSelection();
            return true;
        }

        // Invoked by the owning menu on focus/disable. It never cancels a
        // successor selection with a stale descriptor.
        internal void CancelOwnedSelection(FighterBinderSelection expected)
        {
            if (expected != null && ReferenceEquals(expected, selection)) EndSelection();
        }

        private void EndSelection()
        {
            var retired = selection;
            selection = null;
            candidate = null;
            focusedSlot = -1;
            if (retired != null && composition != null)
                composition.ReleaseFighterSeat(retired.SeatToken);
            for (int i = 0; i < slotColliders.Length; i++)
            {
                if (slotColliders[i] != null) slotColliders[i].enabled = false;
                if (slotPointers[i] != null)
                {
                    slotPointers[i].Click = null;
                    slotPointers[i].enabled = false;
                }
            }
            if (retired != null) UpdatePocketFeedback();
            RetireSelectionCanvas();
        }

        // The single menu poller delegates to this method only in seat mode.
        public bool TryNavigateSelection(FighterBinderSelection expected, ReleaseShellCommand command,
            InputDevice device)
        {
            if (!(device is Keyboard || device is Gamepad) || !SelectionDevice(device) ||
                expected == null || !RefreshNow() || !ReferenceEquals(expected, CurrentSelection)) return false;
            switch (command)
            {
                case ReleaseShellCommand.Back: return TryCancelSelection(expected, device);
                case ReleaseShellCommand.Activate:
                    return candidate != null && candidate.Slot == focusedSlot
                        ? TryConfirmSelection(expected, candidate, device)
                        : TrySelectSlot(expected, focusedSlot, device);
                case ReleaseShellCommand.Previous: return MoveFocus(-FighterBinderPageLayout.Columns, device);
                case ReleaseShellCommand.Next: return MoveFocus(FighterBinderPageLayout.Columns, device);
                case ReleaseShellCommand.Left: return MoveFocus(-1, device);
                case ReleaseShellCommand.Right: return MoveFocus(1, device);
                default: return false;
            }
        }

        private bool MoveFocus(int delta, InputDevice device)
        {
            int index = binding.PageIndex * FighterBinderPageLayout.SlotsPerPage + focusedSlot + delta;
            if (index < 0 || index >= composition.Fighters.Count) return false;
            int page = index / FighterBinderPageLayout.SlotsPerPage;
            int slot = index % FighterBinderPageLayout.SlotsPerPage;
            if (page != binding.PageIndex) return ChangePage(page, device, slot);
            if (binding.FighterAt(slot) == null) return false;
            focusedSlot = slot;
            candidate = null; // Moving focus is not candidate selection.
            lastInteractionFrame = Time.frameCount;
            UpdatePocketFeedback();
            if (!BuildSelectionCanvas()) { EndSelection(); return false; }
            return true;
        }

        private bool ChangePage(int requested, InputDevice device, int initialSlot)
        {
            if (!SelectionDevice(device) || !Current || requested < 0 ||
                requested >= binding.PageCount || requested == binding.PageIndex) return false;
            int seat = SelectionCurrent ? selection.Seat : -1;
            // End the old exact seat token before replacing the page.
            EndSelection();
            pageIndex = requested;
            if (!RefreshNow()) return false;
            lastInteractionFrame = Time.frameCount;
            return seat < 0 || BeginSelection(seat, initialSlot);
        }

        private void UpdatePocketFeedback()
        {
            // Color the physical pocket and lift the chosen replica slightly;
            // no modification to the prefab asset or gameplay card.
            for (int i = 0; i < pockets.Length; i++)
            {
                if (pockets[i] == null) continue;
                var border = pockets[i].Find("Pocket border");
                var renderer = border != null ? border.GetComponent<Renderer>() : null;
                bool chosen = candidate != null && candidate.Slot == i;
                bool cursor = selection != null && focusedSlot == i;
                if (renderer != null)
                {
                    var color = chosen ? new Color(1f, 0.70f, 0.17f) :
                        cursor ? new Color(0.21f, 0.70f, 0.95f) : new Color(0.24f, 0.35f, 0.44f);
                    var block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", color);
                    block.SetColor("_Color", color);
                    renderer.SetPropertyBlock(block);
                }
                if (cards[i] != null)
                    cards[i].transform.localPosition = new Vector3(0, chosen ? 0.13f : 0.041f, 0);
            }
        }

        private bool BuildSelectionCanvas()
        {
            RetireSelectionCanvas();
            if (!SelectionCurrent) return false;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) return false;
            selectionCanvas = new GameObject("Tabletop Fighter Selection", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded && selectionCanvas.scene != gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(selectionCanvas, gameObject.scene);
            var canvas = selectionCanvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 25;
            var scaler = selectionCanvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var panel = Rect("Confirm fighter panel", selectionCanvas.transform);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0);
            panel.pivot = new Vector2(0.5f, 0);
            panel.anchoredPosition = new Vector2(0, 95);
            panel.sizeDelta = new Vector2(540, 132);
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = new Color(0.07f, 0.10f, 0.15f, 0.94f);
            bg.raycastTarget = false;
            var status = Rect("Seat and candidate", panel);
            status.anchorMin = new Vector2(0, 0.49f);
            status.anchorMax = Vector2.one;
            status.offsetMin = status.offsetMax = Vector2.zero;
            AddText(status, font, "Player " + (selection.Seat + 1) + " — " +
                (candidate == null ? "Select a fighter card" : candidate.DisplayName + " selected") +
                "\n" + (candidate == null ? "Arrows / D-pad · Enter / South selects" : "Confirm fighter to assign this seat"), true);
            var expected = selection;
            var chosen = candidate;
            AddSelectionButton(panel, font, "Cancel", 0, 0.40f, true, mouse => TryCancelSelection(expected, mouse));
            AddSelectionButton(panel, font, "Confirm fighter", 0.40f, 1, chosen != null,
                mouse => TryConfirmSelection(expected, chosen, mouse));
            return true;
        }

        private static void AddSelectionButton(RectTransform panel, Font font, string title,
            float min, float max, bool enabled, Action<Mouse> click)
        {
            var rect = Rect(title, panel);
            rect.anchorMin = new Vector2(min, 0);
            rect.anchorMax = new Vector2(max, 0.44f);
            rect.offsetMin = new Vector2(5, 5);
            rect.offsetMax = new Vector2(-5, -2);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = enabled ? new Color(0.13f, 0.24f, 0.33f) : new Color(0.11f, 0.14f, 0.18f);
            image.raycastTarget = enabled;
            if (enabled) rect.gameObject.AddComponent<ReleasePointerControl>().Click = click;
            var label = Rect("Label", rect);
            label.anchorMin = Vector2.zero;
            label.anchorMax = Vector2.one;
            label.offsetMin = label.offsetMax = Vector2.zero;
            AddText(label, font, title, enabled);
        }

        private void RetireSelectionCanvas()
        {
            if (selectionCanvas == null) return;
            foreach (var p in selectionCanvas.GetComponentsInChildren<ReleasePointerControl>(true)) p.Click = null;
            selectionCanvas.SetActive(false);
            DestroyOwned(selectionCanvas);
            selectionCanvas = null;
        }
    }
}
