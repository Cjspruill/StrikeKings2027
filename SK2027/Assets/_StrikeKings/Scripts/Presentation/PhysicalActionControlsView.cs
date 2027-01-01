using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace StrikeKings.Presentation
{
    public enum PhysicalActionControlKind
    {
        Reveal, ShowHand, StageAction, StageAttackVariant, Confirm, Cancel,
        Undo, Reaction, ConfirmEmptyCleanup
    }

    // Historical control descriptor. Only the exact current descriptor may
    // invoke the view; a label or index alone is never authorization.
    public sealed class PhysicalActionControl
    {
        public PhysicalActionControlKind Kind { get; }
        public string Label { get; }
        public int? ActionIndex { get; }
        public GameCommandType? ReactionType { get; }
        public bool Selected { get; }

        internal PhysicalActionControl(PhysicalActionControlKind kind, string label,
            int? index = null, GameCommandType? reaction = null, bool selected = false)
        {
            Kind = kind; Label = label; ActionIndex = index; ReactionType = reaction; Selected = selected;
        }

        internal bool SameAs(PhysicalActionControl other) => other != null &&
            Kind == other.Kind && Label == other.Label && ActionIndex == other.ActionIndex &&
            ReactionType == other.ReactionType && Selected == other.Selected;
    }

    // Compact, opt-in hybrid overlay. Never claims input, ticks gameplay,
    // creates an EventSystem or constructs GameCommands. Uses the project's
    // ReleasePointerControl (actual enrolled Mouse, not generic Submit).
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhysicalCombatActionView))]
    [DefaultExecutionOrder(40)]
    public sealed class PhysicalActionControlsView : MonoBehaviour
    {
        [SerializeField] private bool renderScreenControls = true;
        [SerializeField, Range(2, 6)] private int choicesPerPage = 4;
        private PhysicalEnergyBoardView board;
        private PhysicalHandInteractionView hand;
        private PhysicalCombatActionView combat;
        private PhysicalEnergyBoardView observedBoard;
        private PresentationDecisionBinding decision;
        private PresentationLifetimeToken handGeneration;
        private PhysicalCombatBinding combatBinding;
        private PhysicalActionControl[] controls = Array.Empty<PhysicalActionControl>();
        private string heading = string.Empty;
        private string detail = string.Empty;
        private bool queued;
        private int[] attackOrder = Array.Empty<int>();
        private int[] cleanupOrder = Array.Empty<int>();
        private int? selectedIndex;
        private int attackRevision;
        private int page;
        private int renderedPageSize;
        private GameObject canvas;
        private RectTransform panel;
        private Text headerText, detailText;
        private RectTransform rows;
        private Font font;

        private PhysicalEnergyBoardView Board => board != null ? board : (board = GetComponent<PhysicalEnergyBoardView>());
        private PhysicalHandInteractionView Hand => hand != null ? hand : (hand = GetComponent<PhysicalHandInteractionView>());
        private PhysicalCombatActionView Combat => combat != null ? combat : (combat = GetComponent<PhysicalCombatActionView>());
        private PresentationLifecycleDriver Driver => Board != null ? Board.SourceDriver : null;

        private bool CanRead => isActiveAndEnabled && Board != null &&
            Board.AllowsActionControls && Board.PublicZonesCurrent && Driver != null &&
            Driver.OwnsInput && Driver.CurrentDecision != null &&
            Hand != null && Hand.isActiveAndEnabled && Combat != null && Combat.isActiveAndEnabled;

        private bool Current => CanRead && decision != null &&
            ReferenceEquals(decision, Driver.CurrentDecision) &&
            ReferenceEquals(handGeneration, Hand.CurrentInteractionGeneration) &&
            ReferenceEquals(combatBinding, Combat.CurrentBinding);
        public PresentationDecisionBinding CurrentDecision => Current ? decision : null;
        public IReadOnlyList<PhysicalActionControl> Controls => Current
            ? Array.AsReadOnly(controls) : Array.Empty<PhysicalActionControl>();
        public string Heading => Current ? heading : string.Empty;
        public string Detail => Current ? detail : string.Empty;
        public bool SubmissionQueued => Current && Driver.IsSubmissionQueued(decision);
        public Canvas ScreenCanvas => canvas != null ? canvas.GetComponent<Canvas>() : null;

        private void LateUpdate() => RefreshNow();
        private void OnDisable() { ClearPresentation(); Detach(); DestroyCanvas(); }
        private void OnDestroy()
        {
            ClearPresentation(); Detach(); DestroyCanvas();
        }
        private void OnApplicationFocus(bool focused) { if (!focused) ClearPresentation(); }

        public void SetPresentationEnabled(bool value)
        {
            if (!value) { enabled = false; ClearPresentation(); Detach(); DestroyCanvas(); return; }
            if (enabled) return;
            ClearPresentation();
            enabled = true;
        }

        public void SetRenderScreenControls(bool value)
        {
            if (renderScreenControls == value) return;
            renderScreenControls = value;
            if (!value) { HideCanvas(); DestroyCanvas(); }
            else RefreshNow();
        }

        private void Observe()
        {
            if (ReferenceEquals(observedBoard, Board)) return;
            Detach();
            observedBoard = Board;
            if (observedBoard != null)
                observedBoard.PrivatePresentationInvalidating += ClearPresentation;
        }

        private void Detach()
        {
            if (observedBoard != null)
                observedBoard.PrivatePresentationInvalidating -= ClearPresentation;
            observedBoard = null;
        }

        private static bool Dedicated(GameCommandType type)
            => type == GameCommandType.ConfirmReactionReadiness ||
               type == GameCommandType.ClaimReaction || type == GameCommandType.DeclineReaction;

        private static string CardName(ReleaseSceneDecisionView source, int id)
        {
            // Only already-authorized own hand/discard, never a guessed name.
            var card = source.OwnHand.Concat(source.OwnDiscard).FirstOrDefault(c => c.InstanceId == id);
            return card != null && !string.IsNullOrWhiteSpace(card.DisplayName) ? card.DisplayName : "Card";
        }

        private static string Humanize(string value)
        {
            var result = new System.Text.StringBuilder();
            for (int i = 0; i < value.Length; i++)
            {
                if (i > 0 && char.IsUpper(value[i]) && !char.IsUpper(value[i - 1])) result.Append(' ');
                result.Append(value[i]);
            }
            return result.ToString();
        }

        private static string Describe(ReleaseSceneDecisionView source, ReleaseSceneActionView action)
        {
            if (action.AttackSelections.Count > 0)
                return string.Join(" → ", action.AttackSelections.Select(s =>
                    CardName(source, s.CardInstanceId) + " (" + Humanize(s.AssignedTier.ToString()) +
                    (s.RequestsTierSubstitution ? ", substitution" : "") + ")"));
            if (action.ReactionChoice.HasValue)
            {
                var choice = action.ReactionChoice.Value;
                return "React: " + CardName(source, choice.CardInstanceId) +
                    (choice.Choice == FightOrFlightChoice.None ? "" : " — " + choice.Choice);
            }
            return Humanize(action.Type.ToString()) + (action.CardInstanceId.HasValue
                ? ": " + CardName(source, action.CardInstanceId.Value) : "");
        }

        private static string ReactionLabel(GameCommandType type)
        {
            switch (type)
            {
                case GameCommandType.ConfirmReactionReadiness: return "Ready";
                case GameCommandType.ClaimReaction: return "Claim reaction";
                case GameCommandType.DeclineReaction: return "Decline reaction";
                default: return "Reaction";
            }
        }

        // Display-only estimate from the captured host timing. No action
        // eligibility is determined by this value, even if it reaches zero.
        public static double? RemainingClaimDisplay(PresentationReactionTiming timing, double now)
        {
            if (timing == null || timing.State != ReactionWindowState.Available ||
                !timing.RemainingClaimSecondsAtCapture.HasValue) return null;
            double atCapture = timing.RemainingClaimSecondsAtCapture.Value;
            if (double.IsNaN(atCapture) || double.IsInfinity(atCapture)) return null;
            double elapsed = double.IsNaN(now) || double.IsInfinity(now)
                ? 0 : Math.Max(0, now - timing.CapturedAtSeconds);
            return Math.Max(0, atCapture - elapsed);
        }

        private string ReactionDetail(PresentationDecisionBinding current)
        {
            var timing = Driver.GetReactionTiming(current);
            if (timing == null) return "";
            double? remaining = RemainingClaimDisplay(timing, Time.unscaledTimeAsDouble);
            return Humanize(timing.State.ToString()) +
                (remaining.HasValue ? "  •  " + remaining.Value.ToString("0.0") + "s" : "");
        }

        private PhysicalActionControl[] Project(PresentationDecisionBinding current,
            out string title, out string info)
        {
            var result = new List<PhysicalActionControl>();
            title = "Match actions";
            info = "";
            if (Driver.IsSubmissionQueued(current))
            {
                title = "Resolving";
                info = "Waiting for match update";
                return result.ToArray();
            }
            if (Driver.RequiresReveal(current))
            {
                title = "Pass control";
                info = "Only the deciding player may reveal their hand.";
                result.Add(new PhysicalActionControl(PhysicalActionControlKind.Reveal, "Reveal hand"));
                return result.ToArray();
            }

            var reaction = Driver.ReactionControls(current);
            foreach (var type in reaction)
                result.Add(new PhysicalActionControl(PhysicalActionControlKind.Reaction, ReactionLabel(type), reaction: type));
            var source = Driver.RevealedDecision(current);
            if (source == null)
            {
                title = "Reaction";
                info = ReactionDetail(current);
                return result.ToArray(); // dedicated public controls only
            }

            if (!ReferenceEquals(Board.RevealedHandDecision, current) ||
                !ReferenceEquals(Hand.CurrentDecision, current))
            {
                title = reaction.Count == 0 ? "Private hand" : "Reaction";
                if (reaction.Count > 0) info = ReactionDetail(current);
                result.Add(new PhysicalActionControl(PhysicalActionControlKind.ShowHand, "Show authorized hand"));
                return result.ToArray();
            }

            int? selected = Driver.SelectedActionIndex(current);
            var attack = Combat.CurrentBinding;
            var order = attack == null ? Array.Empty<int>() : Combat.OrderedCardIds;
            bool composing = order.Count > 0;
            if (source.RequiredCleanupDiscardCount.HasValue)
            {
                title = "Discard cards";
                int required = source.RequiredCleanupDiscardCount.Value;
                int count = Driver.CleanupSelection(current).Count;
                info = count + " / " + required + " selected";
                if (required == 0 && !Driver.IsSelectionReady(current))
                    result.Add(new PhysicalActionControl(PhysicalActionControlKind.ConfirmEmptyCleanup, "Stage cleanup"));
            }
            else if (composing)
            {
                title = "Attack sequence";
                info = AttackBudget() + "\n";
                if (Combat.CanonicalActionIndex is int index &&
                    Combat.TryGetMatchingOffer(attack, index, out var offer))
                    info += string.Join("\n", offer.AttackSelections.Select((s, i) =>
                        (i + 1) + ". " + CardName(source, s.CardInstanceId) + " (" +
                        Humanize(s.AssignedTier.ToString()) +
                        (s.RequestsTierSubstitution ? ", substitution" : "") + ")"));
                result.Add(new PhysicalActionControl(PhysicalActionControlKind.Undo, "Undo last card"));
            }
            else
            {
                if (source.ReactionState.HasValue) { title = "Reaction"; info = ReactionDetail(current); }
                else if (attack != null)
                {
                    title = "Attack sequence";
                    info = AttackBudget() + "\n" + (Combat.NextCardIds.Count > 0
                        ? "Select attack cards on the table." : "No affordable attack available.");
                }
                foreach (var action in source.Actions)
                {
                    if (Dedicated(action.Type) || action.Type == GameCommandType.None ||
                        action.Type == GameCommandType.DeclareAttackSequence ||
                        action.Type == GameCommandType.ResolveMandatoryCleanup) continue;
                    result.Add(new PhysicalActionControl(PhysicalActionControlKind.StageAction,
                        Describe(source, action), action.Index, selected: selected == action.Index));
                }
            }

            bool selectedExternalAttack = selected.HasValue &&
                source.Actions.Any(a => a.Index == selected && a.Type == GameCommandType.DeclareAttackSequence);
            if (composing && Combat.CanConfirm)
                result.Add(new PhysicalActionControl(PhysicalActionControlKind.Confirm, "Confirm Attack",
                    Combat.CanonicalActionIndex));
            else if (!composing && !selectedExternalAttack && Driver.IsSelectionReady(current))
                result.Add(new PhysicalActionControl(PhysicalActionControlKind.Confirm, "Confirm"));
            if (composing || selected.HasValue || Driver.CleanupSelection(current).Count > 0 ||
                Driver.IsSelectionReady(current))
                result.Add(new PhysicalActionControl(PhysicalActionControlKind.Cancel, "Cancel selection"));
            return result.ToArray();
        }

        private string AttackBudget() => "Placed energy: " + Combat.PlacedEnergy +
            "  |  Reserved: " + Combat.ReservedEnergy + "\nRunning available: " + Combat.RunningEnergy;

        // After board, hand and combat refresh (normal execution order 40).
        // Descriptor identities survive identical captures, not a changed
        // decision, hand generation, composer generation or control list.
        public bool RefreshNow()
        {
            if (!CanRead) { ClearPresentation(); return false; }
            Observe();
            var expected = Driver.CurrentDecision;
            var next = Project(expected, out string title, out string info);
            var generation = Hand.CurrentInteractionGeneration;
            var attack = Combat.CurrentBinding;
            bool nextQueued = Driver.IsSubmissionQueued(expected);
            var nextAttackOrder = attack != null ? Combat.OrderedCardIds.ToArray() : Array.Empty<int>();
            var nextCleanupOrder = Driver.CleanupSelection(expected).ToArray();
            int? nextSelected = Driver.SelectedActionIndex(expected);
            int nextAttackRevision = attack != null ? Combat.DraftRevision : 0;
            bool changed = !ReferenceEquals(decision, expected) ||
                !ReferenceEquals(handGeneration, generation) || !ReferenceEquals(combatBinding, attack) ||
                queued != nextQueued || selectedIndex != nextSelected || attackRevision != nextAttackRevision ||
                !attackOrder.SequenceEqual(nextAttackOrder) || !cleanupOrder.SequenceEqual(nextCleanupOrder) ||
                controls.Length != next.Length ||
                controls.Where((c, i) => i >= next.Length || !c.SameAs(next[i])).Any();
            if (changed) { controls = next; page = 0; }
            decision = expected; handGeneration = generation; combatBinding = attack;
            heading = title; detail = info; queued = nextQueued;
            attackOrder = nextAttackOrder; cleanupOrder = nextCleanupOrder; selectedIndex = nextSelected;
            attackRevision = nextAttackRevision;
            if (renderScreenControls)
            {
                EnsureCanvas();
                if (canvas != null)
                {
                    bool wasVisible = canvas.activeSelf;
                    canvas.SetActive(true);
                    headerText.text = heading;
                    detailText.text = detail;
                    bool attackDetail = attack != null && !nextQueued;
                    detailText.GetComponent<LayoutElement>().preferredHeight = attackDetail
                        ? (nextAttackOrder.Length > 0 ? 148 : 84) : 48;
                    detailText.gameObject.SetActive(!string.IsNullOrEmpty(detail));
                    if (changed || !wasVisible || renderedPageSize != PageSize) RebuildRows();
                }
            }
            else HideCanvas();
            return true;
        }

        public bool TryInvoke(PhysicalActionControl expected, Mouse mouse)
        {
            // Reproject on click, so a captured press cannot use stale labels
            // or indices after a draft/selection/decision change.
            if (expected == null || !RefreshNow() || !Current ||
                !controls.Any(c => ReferenceEquals(c, expected)) || queued) return false;
            var current = decision;
            bool accepted;
            switch (expected.Kind)
            {
                case PhysicalActionControlKind.Reveal:
                    accepted = Driver.TryRevealPointer(current, mouse);
                    if (accepted) PrepareHand(current);
                    break;
                case PhysicalActionControlKind.ShowHand:
                    accepted = Driver.CanUseRevealedPointer(current, mouse) && PrepareHand(current);
                    break;
                case PhysicalActionControlKind.Reaction:
                    accepted = expected.ReactionType.HasValue &&
                        Driver.TryQueuePointerReaction(current, expected.ReactionType.Value, mouse);
                    break;
                case PhysicalActionControlKind.StageAttackVariant:
                    // Kept as an enum value for compatibility; no physical
                    // control exposes or executes attack variants anymore.
                    return false;
                case PhysicalActionControlKind.StageAction:
                    accepted = expected.ActionIndex.HasValue &&
                        Driver.CanUseRevealedPointer(current, mouse) &&
                        Driver.TrySelectPointerAction(current, expected.ActionIndex.Value, mouse);
                    if (accepted) { Hand.RefreshNow(); Combat.RefreshNow(); }
                    break;
                case PhysicalActionControlKind.ConfirmEmptyCleanup:
                    accepted = Driver.CanUseRevealedPointer(current, mouse) &&
                        Driver.TrySetPointerCleanup(current, Array.Empty<PresentationCardIdentity>(), mouse);
                    if (accepted) Hand.RefreshNow();
                    break;
                case PhysicalActionControlKind.Confirm:
                    accepted = expected.ActionIndex.HasValue
                        ? combatBinding != null && Combat.CanonicalActionIndex == expected.ActionIndex &&
                            Combat.TryConfirm(combatBinding, mouse)
                        : Combat.OrderedCardIds.Count == 0 && Hand.TryConfirmSelection(current, mouse);
                    break;
                case PhysicalActionControlKind.Cancel:
                    accepted = combatBinding != null && Combat.OrderedCardIds.Count > 0
                        ? Combat.TryCancel(combatBinding, mouse) : Hand.TryClearSelection(current, mouse);
                    if (accepted) Combat.RefreshNow();
                    break;
                case PhysicalActionControlKind.Undo:
                    accepted = combatBinding != null && Combat.TryUndo(combatBinding, mouse);
                    break;
                default: return false;
            }
            RefreshNow();
            return accepted;
        }

        private bool PrepareHand(PresentationDecisionBinding current)
        {
            // Camera preparation synchronously retires the old panel via the
            // board's privacy notification. Recreate only once the new view is current.
            if (!Board.TryPrepareAuthorizedHandCamera(current) || !Board.ReconcileNow() ||
                !Hand.RefreshNow()) return false;
            Combat.RefreshNow();
            return true;
        }

        public void ClearPresentation()
        {
            decision = null; handGeneration = null; combatBinding = null;
            controls = Array.Empty<PhysicalActionControl>();
            heading = detail = string.Empty; queued = false; page = 0;
            attackOrder = cleanupOrder = Array.Empty<int>(); selectedIndex = null; attackRevision = 0;
            HideCanvas();
        }

        // The overlay is optional and only the compact panel is raycastable.
        // Runtime content is created once; identical snapshots keep controls
        // alive so press/release across frames can complete.
        private int PageSize => Mathf.Clamp(choicesPerPage, 2, 6);
        private static bool Choice(PhysicalActionControl c)
            => c.Kind == PhysicalActionControlKind.StageAction;

        private void EnsureCanvas()
        {
            if (canvas != null) return;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) return;
            canvas = new GameObject("Tabletop Action Controls", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            // Screen Space Overlay must be a top-level canvas; it is
            // explicitly owned and destroyed by this component.
            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded && canvas.scene != gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(canvas, gameObject.scene);
            var surface = canvas.GetComponent<Canvas>();
            surface.renderMode = RenderMode.ScreenSpaceOverlay;
            surface.sortingOrder = 20;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            panel = Rect("Action Panel", canvas.transform);
            panel.anchorMin = panel.anchorMax = new Vector2(1, 0);
            panel.pivot = new Vector2(1, 0);
            panel.anchoredPosition = new Vector2(-24, 24);
            panel.sizeDelta = new Vector2(380, 0);
            var background = panel.gameObject.AddComponent<Image>();
            background.color = new Color(0.07f, 0.10f, 0.15f, 0.96f);
            var layout = Vertical(panel, 8);
            layout.padding = new RectOffset(12, 12, 12, 12);
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            headerText = Label(panel, 24, 32);
            headerText.fontStyle = FontStyle.Bold;
            detailText = Label(panel, 17, 48);
            detailText.resizeTextForBestFit = true;
            detailText.resizeTextMinSize = 12;
            detailText.resizeTextMaxSize = 17;
            rows = Rect("Actions", panel);
            Vertical(rows, 6);
            // A nested layout group supplies preferred height to the panel.
            canvas.SetActive(false);
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static VerticalLayoutGroup Vertical(RectTransform target, float spacing)
        {
            var layout = target.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = true; layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            return layout;
        }

        private Text Label(RectTransform parent, int size, float height)
        {
            var rect = Rect("Label", parent);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font; text.fontSize = size;
            text.color = new Color(0.92f, 0.95f, 1f);
            text.alignment = TextAnchor.MiddleLeft;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return text;
        }

        private void Button(string label, bool selected, Action<Mouse> invoke, float height = 54)
        {
            var rect = Rect("Action", rows);
            var hit = rect.gameObject.AddComponent<Image>();
            hit.color = selected ? new Color(0.33f, 0.24f, 0.09f, 1f)
                : new Color(0.13f, 0.24f, 0.33f, 1f);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            var pointer = rect.gameObject.AddComponent<ReleasePointerControl>();
            pointer.Click = invoke;
            var text = Label(rect, 17, height);
            text.text = label;
            var child = text.rectTransform;
            child.anchorMin = Vector2.zero; child.anchorMax = Vector2.one;
            child.offsetMin = new Vector2(10, 3); child.offsetMax = new Vector2(-10, -3);
            // If a long chain wraps, scale text within this provisional row.
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 12; text.resizeTextMaxSize = 17;
        }

        private void RebuildRows()
        {
            ClearRows();
            renderedPageSize = PageSize;
            var choices = controls.Where(Choice).ToArray();
            int maxPage = Math.Max(0, (choices.Length - 1) / PageSize);
            page = Mathf.Clamp(page, 0, maxPage);
            foreach (var c in choices.Skip(page * PageSize).Take(PageSize))
                Button(c.Label, c.Selected, mouse => TryInvoke(c, mouse), 48);
            var snapshot = controls;
            if (page > 0) Button("Previous choices", false, mouse => ChangePage(snapshot, -1, mouse), 32);
            if (page < maxPage) Button("More choices  " + (page + 1) + "/" + (maxPage + 1),
                false, mouse => ChangePage(snapshot, 1, mouse), 32);
            foreach (var c in controls.Where(c => !Choice(c)))
                Button(c.Label, c.Selected || c.Kind == PhysicalActionControlKind.Confirm, mouse => TryInvoke(c, mouse), 46);
        }

        private void ChangePage(PhysicalActionControl[] snapshot, int delta, Mouse mouse)
        {
            if (!RefreshNow() || !ReferenceEquals(snapshot, controls) || queued ||
                !Driver.CanUseRevealedPointer(decision, mouse)) return;
            page = Mathf.Clamp(page + delta, 0, Math.Max(0, (controls.Count(Choice) - 1) / PageSize));
            RebuildRows();
        }

        private void ClearRows()
        {
            if (rows == null) return;
            for (int i = rows.childCount - 1; i >= 0; i--)
            {
                var child = rows.GetChild(i).gameObject;
                foreach (var t in child.GetComponentsInChildren<Text>(true)) t.text = "";
                foreach (var p in child.GetComponentsInChildren<ReleasePointerControl>(true)) p.Click = null;
                child.SetActive(false);
                child.transform.SetParent(null, false);
                Retire(child);
            }
        }

        private void HideCanvas()
        {
            if (canvas == null) return;
            headerText.text = detailText.text = "";
            ClearRows();
            canvas.SetActive(false);
        }

        private void DestroyCanvas()
        {
            if (canvas == null) return;
            HideCanvas();
            Retire(canvas);
            canvas = null; panel = null; rows = null; headerText = detailText = null;
        }

        private static void Retire(GameObject go)
        {
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
    }
}
