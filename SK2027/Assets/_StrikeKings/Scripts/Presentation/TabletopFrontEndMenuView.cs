using System;
using System.Collections.Generic;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace StrikeKings.Presentation
{
    public enum TabletopMenuKind
    {
        Play, Mode, InputScheme, Difficulty, HumanSeat, KeyboardSeat, Seed, Analytics, Launch, BackHome, ChooseFirstFighter, ChooseSecondFighter
    }

    // Immutable, exact screen-bound controls. Old clicks cannot act on a
    // successor setup state, even when the kind/label happen to match.
    public sealed class TabletopMenuControl
    {
        public TabletopMenuKind Kind { get; }
        public string Label { get; }
        public bool Adjustable { get; }
        public bool Available { get; }

        internal TabletopMenuControl(TabletopMenuKind kind, string label, bool adjustable = false,
            bool available = true)
        {
            Kind = kind;
            Label = label;
            Adjustable = adjustable;
            Available = available;
        }
    }

    // The temporary left-side shell leaves the physical tabletop centre
    // available for the forthcoming binder. Never starts an independent
    // session, claims input, chooses a fighter, or polls gameplay.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TabletopFrontEndComposition))]
    [DefaultExecutionOrder(50)]
    public sealed class TabletopFrontEndMenuView : MonoBehaviour
    {
        [SerializeField] private bool renderMenu = true;
        private TabletopFrontEndComposition composition;
        private TabletopFighterBinderView binder;
        private bool projectedBinderAvailable;
        private TabletopFrontEndBinding binding;
        private TabletopMenuControl[] controls = Array.Empty<TabletopMenuControl>();
        private Image[] backgrounds = Array.Empty<Image>();
        private GameObject canvasObject;
        private int selected = -1;
        private int boundFrame = -1, polledFrame = -1;
        private bool focused = true;

        private TabletopFrontEndBinding ReadBinding()
        {
            if (!isActiveAndEnabled || !focused || !renderMenu || composition == null ||
                !composition.isActiveAndEnabled) return null;
            var current = composition.CurrentBinding;
            return current != null && (current.State.Screen == ReleaseFrontEndScreen.Home ||
                current.State.Screen == ReleaseFrontEndScreen.Setup) ? current : null;
        }

        private bool Current => binding != null && ReferenceEquals(binding, ReadBinding());
        public TabletopFrontEndBinding CurrentBinding => Current ? binding : null;
        public IReadOnlyList<TabletopMenuControl> Controls => Current
            ? Array.AsReadOnly(controls) : Array.Empty<TabletopMenuControl>();
        public int SelectedIndex => Current ? selected : -1;
        public Canvas ScreenCanvas => canvasObject != null ? canvasObject.GetComponent<Canvas>() : null;

        private void OnEnable() => focused = true;
        private void OnDisable() => RetireMenu();

        // Explicit lifecycle boundary, equivalent to runtime OnDisable,
        // including retiring the binder seat owned by this menu.
        public void SetPresentationEnabled(bool value)
        {
            if (!value)
            {
                enabled = false;
                RetireMenu();
                return;
            }
            if (enabled) return;
            RetireMenu();
            enabled = true;
        }

        private void OnDestroy() => RetireMenu();
        private void OnApplicationFocus(bool value)
        {
            focused = value;
            if (!value) RetireMenu();
        }

        private void LateUpdate()
        {
            if (RefreshNow()) PollMenu();
            UpdateModalFeedback();
        }

        public void SetRenderMenu(bool enabled)
        {
            if (renderMenu == enabled) return;
            renderMenu = enabled;
            RetireMenu();
        }

        public bool RefreshNow()
        {
            if (composition == null) composition = GetComponent<TabletopFrontEndComposition>();
            if (binder == null) binder = GetComponent<TabletopFighterBinderView>();
            var next = ReadBinding();
            if (next == null)
            {
                RetireMenu();
                return false;
            }
            bool binderAvailable = binder != null && binder.isActiveAndEnabled;
            if (!ReferenceEquals(binding, next) || canvasObject == null ||
                binderAvailable != projectedBinderAvailable)
            {
                TabletopMenuKind? preserve = binding != null && binding.State.Screen == next.State.Screen &&
                    selected >= 0 && selected < controls.Length ? controls[selected].Kind : (TabletopMenuKind?)null;
                ClearCanvas();
                binding = next;
                projectedBinderAvailable = binderAvailable;
                controls = Project(next, binderAvailable);
                selected = Array.FindIndex(controls, c => c.Available && c.Kind == preserve);
                if (selected < 0) selected = Array.FindIndex(controls, c => c.Available);
                boundFrame = Time.frameCount;
                if (!CreateCanvas())
                {
                    RetireMenu();
                    return false;
                }
            }
            return Current;
        }

        private static TabletopMenuControl[] Project(TabletopFrontEndBinding current, bool binderAvailable)
        {
            if (current.State.Screen == ReleaseFrontEndScreen.Home)
                return new[] { new TabletopMenuControl(TabletopMenuKind.Play, "Play") };
            var s = current.State.Setup;
            var result = new List<TabletopMenuControl>
            {
                new TabletopMenuControl(TabletopMenuKind.Mode, "Mode: " +
                    (s.Mode == MatchMode.PlayerVsAI ? "Player vs AI" : "Local multiplayer"), true),
                new TabletopMenuControl(TabletopMenuKind.InputScheme, "Input: " + SchemeName(s.InputScheme), true)
            };
            if (s.Mode == MatchMode.PlayerVsAI)
            {
                result.Add(new TabletopMenuControl(TabletopMenuKind.Difficulty, "Difficulty: " + s.Difficulty, true));
                result.Add(new TabletopMenuControl(TabletopMenuKind.HumanSeat, "Human seat: Player " + (s.HumanSeat + 1), true));
            }
            else if (s.InputScheme == MatchInputScheme.MixedKeyboardMouseAndGamepad)
                result.Add(new TabletopMenuControl(TabletopMenuKind.KeyboardSeat,
                    "Keyboard seat: Player " + (s.KeyboardOnSecondSeat ? 2 : 1), true));
            result.Add(new TabletopMenuControl(TabletopMenuKind.Seed, "Seed: " + s.Seed, true));
            result.Add(new TabletopMenuControl(TabletopMenuKind.Analytics, "Analytics: " + (s.CaptureAnalytics ? "On" : "Off"), true));
            if (binderAvailable)
            {
                result.Add(new TabletopMenuControl(TabletopMenuKind.ChooseFirstFighter,
                    current.FirstFighterConfirmed ? "Change Player 1 fighter" : "Choose Player 1 fighter"));
                result.Add(new TabletopMenuControl(TabletopMenuKind.ChooseSecondFighter,
                    current.SecondFighterConfirmed ? "Change Player 2 fighter" : "Choose Player 2 fighter"));
            }
            result.Add(new TabletopMenuControl(TabletopMenuKind.Launch, "Start match", available: current.CanLaunch));
            result.Add(new TabletopMenuControl(TabletopMenuKind.BackHome, "Back"));
            return result.ToArray();
        }

        private static string SchemeName(MatchInputScheme scheme)
        {
            switch (scheme)
            {
                case MatchInputScheme.KeyboardMouse: return "Keyboard / mouse";
                case MatchInputScheme.Gamepad: return "Controller";
                case MatchInputScheme.SharedKeyboardMouse: return "Shared keyboard / mouse";
                case MatchInputScheme.TwoGamepads: return "Two controllers";
                case MatchInputScheme.MixedKeyboardMouseAndGamepad: return "Keyboard + controller";
                default: return scheme.ToString();
            }
        }

        private static T Cycle<T>(T[] values, T current, int direction)
        {
            int i = Array.IndexOf(values, current);
            return values[(Math.Max(0, i) + (direction < 0 ? values.Length - 1 : 1)) % values.Length];
        }

        private static ReleaseMatchSetup Adjust(ReleaseMatchSetup s, TabletopMenuKind kind, int direction)
        {
            switch (kind)
            {
                case TabletopMenuKind.Mode:
                    return s.WithMode(s.Mode == MatchMode.PlayerVsAI ? MatchMode.LocalPlayerVsPlayer : MatchMode.PlayerVsAI);
                case TabletopMenuKind.InputScheme:
                    var schemes = s.Mode == MatchMode.PlayerVsAI
                        ? new[] { MatchInputScheme.KeyboardMouse, MatchInputScheme.Gamepad }
                        : new[] { MatchInputScheme.SharedKeyboardMouse, MatchInputScheme.TwoGamepads,
                            MatchInputScheme.MixedKeyboardMouseAndGamepad };
                    return s.With(inputScheme: Cycle(schemes, s.InputScheme, direction));
                case TabletopMenuKind.Difficulty:
                    return s.With(difficulty: Cycle(new[] { AIDifficulty.Easy, AIDifficulty.Medium, AIDifficulty.Hard },
                        s.Difficulty, direction));
                case TabletopMenuKind.HumanSeat: return s.With(humanSeat: 1 - s.HumanSeat);
                case TabletopMenuKind.KeyboardSeat: return s.With(keyboardOnSecondSeat: !s.KeyboardOnSecondSeat);
                case TabletopMenuKind.Seed: return s.With(seed: unchecked(s.Seed + (direction < 0 ? -1 : 1)));
                case TabletopMenuKind.Analytics: return s.With(captureAnalytics: !s.CaptureAnalytics);
                default: return null;
            }
        }

        private static bool ShellDevice(InputDevice device)
            => ReleaseShellInput.IsConnected(device) &&
                (device is Mouse || device is Keyboard || device is Gamepad);

        public bool TryInvoke(TabletopMenuControl expected, int direction, InputDevice device)
        {
            if (expected == null || !ShellDevice(device) || !RefreshNow() ||
                !expected.Available || (direction != -1 && direction != 1)) return false;
            // While the binder owns navigation, the ordinary setup controls
            // cannot change settings, navigate Home, or launch a match.
            if (binder != null && binder.CurrentSelection != null) return false;
            int index = Array.IndexOf(controls, expected);
            if (index < 0) return false;
            selected = index;
            var current = binding;
            bool accepted;
            switch (expected.Kind)
            {
                case TabletopMenuKind.ChooseFirstFighter:
                case TabletopMenuKind.ChooseSecondFighter:
                    accepted = binder != null && binder.TryBeginSelection(current,
                        expected.Kind == TabletopMenuKind.ChooseFirstFighter ? 0 : 1, device);
                    break;
                case TabletopMenuKind.Play: accepted = composition.TryOpenSetup(current); break;
                case TabletopMenuKind.BackHome: accepted = composition.TryBackHome(current); break;
                case TabletopMenuKind.Launch: accepted = composition.TryLaunch(current); break;
                default:
                    if (!expected.Adjustable) return false;
                    var candidate = Adjust(current.State.Setup, expected.Kind, direction);
                    accepted = candidate != null && composition.TryConfigureSetup(current, candidate);
                    break;
            }
            RefreshNow();
            UpdateModalFeedback();
            UpdateSelection();
            return accepted;
        }

        // Input-only shell. Existing input helper rejects simultaneous
        // ambiguous device edges; no gameplay enrollment is needed pre-match.
        public bool TryNavigate(ReleaseShellCommand command, InputDevice device)
        {
            if (!ShellDevice(device) || !(device is Keyboard || device is Gamepad) || !RefreshNow()) return false;
            if (binder != null && binder.CurrentSelection != null)
            {
                bool accepted = binder.TryNavigateSelection(binder.CurrentSelection, command, device);
                RefreshNow();
                UpdateModalFeedback();
                return accepted;
            }
            switch (command)
            {
                case ReleaseShellCommand.Previous: return MoveSelection(-1);
                case ReleaseShellCommand.Next: return MoveSelection(1);
                case ReleaseShellCommand.Left:
                case ReleaseShellCommand.Right:
                    return selected >= 0 && controls[selected].Adjustable &&
                        TryInvoke(controls[selected], command == ReleaseShellCommand.Left ? -1 : 1, device);
                case ReleaseShellCommand.Activate:
                    return selected >= 0 && TryInvoke(controls[selected], 1, device);
                case ReleaseShellCommand.Back:
                    var back = Array.Find(controls, c => c.Kind == TabletopMenuKind.BackHome);
                    return back != null && TryInvoke(back, 1, device);
                default: return false;
            }
        }

        private bool MoveSelection(int delta)
        {
            if (selected < 0) return false;
            for (int i = 1; i <= controls.Length; i++)
            {
                int next = (selected + delta * i + controls.Length) % controls.Length;
                if (!controls[next].Available) continue;
                selected = next;
                UpdateSelection();
                return true;
            }
            return false;
        }

        private void PollMenu()
        {
            int frame = Time.frameCount;
            if (!Current || boundFrame == frame || polledFrame == frame ||
                (binder != null && binder.LastInteractionFrame == frame)) return;
            polledFrame = frame;
            var edge = ReleaseShellInput.ReadMenu();
            if (edge.Command != ReleaseShellCommand.None) TryNavigate(edge.Command, edge.Device);
        }

        private string FighterStatus(int seat)
        {
            bool confirmed = seat == 0 ? binding.FirstFighterConfirmed : binding.SecondFighterConfirmed;
            if (!confirmed) return "Player " + (seat + 1) + ": Not selected";
            string id = seat == 0 ? binding.State.Setup.PlayerOneFighterId : binding.State.Setup.PlayerTwoFighterId;
            foreach (var fighter in composition.Fighters)
                if (string.Equals(fighter.FighterId, id, StringComparison.Ordinal))
                    return "Player " + (seat + 1) + ": " + fighter.DisplayName;
            return "Player " + (seat + 1) + ": Confirmed";
        }

        private bool CreateCanvas()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) return false;
            canvasObject = new GameObject("Tabletop Front-End Menu", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded && canvasObject.scene != gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(canvasObject, gameObject.scene);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 23;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            bool setup = binding.State.Screen == ReleaseFrontEndScreen.Setup;
            float firstRow = setup ? 132f : 70f;
            float panelHeight = firstRow + controls.Length * 54f + (setup ? 58f : 36f);
            var panel = Rect("Menu panel", canvasObject.transform);
            panel.anchorMin = panel.anchorMax = new Vector2(0, 1);
            panel.pivot = new Vector2(0, 1);
            panel.anchoredPosition = new Vector2(24, -24);
            panel.sizeDelta = new Vector2(452, panelHeight);
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = new Color(0.07f, 0.10f, 0.15f, 0.94f);
            bg.raycastTarget = false;
            var title = Rect("Title", panel);
            Place(title, 16, -12, 420, 48);
            Label(title, font, setup ? "Match setup" : "Strike Kings", 30, FontStyle.Bold);
            if (setup)
            {
                var fighters = Rect("Fighter confirmations", panel);
                Place(fighters, 16, -66, 420, 60);
                Label(fighters, font, FighterStatus(0) + "\n" + FighterStatus(1), 20, FontStyle.Normal);
            }
            backgrounds = new Image[controls.Length];
            for (int i = 0; i < controls.Length; i++)
            {
                var control = controls[i];
                var row = Rect(control.Kind.ToString(), panel);
                Place(row, 16, -firstRow - i * 54, 420, 46);
                var background = row.gameObject.AddComponent<Image>();
                backgrounds[i] = background;
                background.raycastTarget = control.Available;
                if (control.Available)
                    row.gameObject.AddComponent<ReleasePointerControl>().Click = mouse => TryInvoke(control, 1, mouse);
                if (control.Adjustable)
                {
                    var previous = Rect("Previous", row);
                    Place(previous, 3, -3, 38, 40);
                    AddArrow(previous, font, "<", control, -1);
                    var next = Rect("Next", row);
                    Place(next, 379, -3, 38, 40);
                    AddArrow(next, font, ">", control, 1);
                }
                var caption = Rect("Label", row);
                Place(caption, control.Adjustable ? 44 : 5, -3, control.Adjustable ? 332 : 410, 40);
                var text = Label(caption, font, control.Label, 20, FontStyle.Normal);
                if (!control.Available) text.color = new Color(0.55f, 0.60f, 0.65f);
            }
            var hint = Rect("Navigation help", panel);
            Place(hint, 16, -firstRow - controls.Length * 54, 420, setup ? 50 : 30);
            Label(hint, font, setup
                ? (binding.CanLaunch ? "Both fighters confirmed" : "Select both fighters to start") +
                    "\nArrows / D-pad · Enter / South"
                : "Click Play or press Enter / South", 16, FontStyle.Normal);
            UpdateSelection();
            return true;
        }

        private void AddArrow(RectTransform target, Font font, string label, TabletopMenuControl control, int direction)
        {
            var image = target.gameObject.AddComponent<Image>();
            image.color = new Color(0.20f, 0.34f, 0.43f, 1);
            target.gameObject.AddComponent<ReleasePointerControl>().Click =
                mouse => TryInvoke(control, direction, mouse);
            var text = Rect("Arrow", target);
            text.anchorMin = Vector2.zero;
            text.anchorMax = Vector2.one;
            text.offsetMin = text.offsetMax = Vector2.zero;
            Label(text, font, label, 22, FontStyle.Bold);
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return (RectTransform)child.transform;
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static Text Label(RectTransform rect, Font font, string label, int size, FontStyle style)
        {
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.text = label;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 12;
            text.resizeTextMaxSize = size;
            return text;
        }

        private void UpdateModalFeedback()
        {
            if (!Current) return;
            // Leave the setup visible for context but suppress its pointer
            // targets while the binder owns focus. Restore them on exit.
            bool modal = binder != null && binder.CurrentSelection != null;
            if (modal == menuModal) return;
            menuModal = modal;
            UpdateSelection();
            foreach (var pointer in canvasObject.GetComponentsInChildren<ReleasePointerControl>(true))
                pointer.enabled = !modal;
        }

        private bool menuModal;
        private void UpdateSelection()
        {
            for (int i = 0; i < backgrounds.Length; i++)
                if (backgrounds[i] != null)
                    backgrounds[i].color = !controls[i].Available ? new Color(0.11f, 0.14f, 0.18f, 1f) :
                        i == selected && !menuModal ? new Color(0.33f, 0.24f, 0.09f, 1f) : new Color(0.13f, 0.24f, 0.33f, 1f);
        }

        private void RetireMenu()
        {
            if (binder != null) binder.CancelOwnedSelection(binder.CurrentSelection);
            ClearCanvas();
        }

        public void ClearOwnedVisuals() => RetireMenu();

        private void ClearCanvas()
        {
            binding = null;
            menuModal = false;
            controls = Array.Empty<TabletopMenuControl>();
            backgrounds = Array.Empty<Image>();
            selected = -1;
            boundFrame = -1;
            if (canvasObject != null)
            {
                foreach (var p in canvasObject.GetComponentsInChildren<ReleasePointerControl>(true)) p.Click = null;
                foreach (var t in canvasObject.GetComponentsInChildren<Text>(true)) t.text = "";
                canvasObject.SetActive(false);
                if (Application.isPlaying) Destroy(canvasObject);
                else DestroyImmediate(canvasObject);
            }
            canvasObject = null;
        }
    }
}
