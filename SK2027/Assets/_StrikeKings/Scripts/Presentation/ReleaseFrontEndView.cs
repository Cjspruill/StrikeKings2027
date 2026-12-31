using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace StrikeKings.Presentation
{
    [RequireComponent(typeof(ReleaseMatchSceneHost), typeof(ReleaseMatchView))]
    [DisallowMultipleComponent]
    public sealed class ReleaseFrontEndView : MonoBehaviour
    {
        [SerializeField] private ReleaseMatchContent releaseContent;
        private ReleaseMatchSceneHost host;
        private ReleaseMatchView matchView;
        private ReleaseFrontEndFlow flow;
        private GameObject canvasObject, ownedEventSystem;
        private Font font;
        private Text header, hint, firstDetails, secondDetails;
        private Cell home;
        private readonly List<Row> rows = new List<Row>();
        private readonly List<MenuChoice> choices = new List<MenuChoice>();
        private ReleaseFrontEndState rendered;
        private int cursor, changedFrame = -1, handledInputFrame = -1;
        private bool focused = true;
        private string startupError;

        private sealed class Cell
        {
            internal GameObject Object;
            internal Image Image;
            internal Text Text;
            internal ReleasePointerControl Pointer;
        }
        private sealed class Row
        {
            internal Cell Value, Previous, Next;
        }
        private sealed class MenuChoice
        {
            internal string Label;
            internal Action<int> Change;
            internal Action Activate;
        }

        public ReleaseFrontEndState CurrentState => flow?.Current;
        public bool IsMenuVisible => canvasObject != null && canvasObject.activeSelf;
        public string LastError => startupError ?? flow?.LastError;

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            focused = true;
            host = GetComponent<ReleaseMatchSceneHost>();
            matchView = GetComponent<ReleaseMatchView>();
            try
            {
                if (flow == null) flow = new ReleaseFrontEndFlow(releaseContent, host);
                matchView.AttachFrontEnd(flow);
                startupError = null;
            }
            catch (Exception error) { startupError = error.Message; }
            matchView.enabled = false;
            Build();
            SyncScreen();
            changedFrame = Time.frameCount;
        }

        private void OnDisable()
        {
            if (matchView != null) matchView.enabled = false;
            if (canvasObject != null) { canvasObject.SetActive(false); Destroy(canvasObject); }
            if (ownedEventSystem != null) { ownedEventSystem.SetActive(false); Destroy(ownedEventSystem); }
            canvasObject = ownedEventSystem = null;
            rendered = null;
            choices.Clear();
            rows.Clear();
        }

        private void OnApplicationFocus(bool focus)
        {
            focused = focus;
            if (!focus) rendered = null;
            else changedFrame = Time.frameCount;
        }

        private void LateUpdate()
        {
            if (canvasObject == null) return;
            SyncScreen();
            PollMenuControls();
        }

        // The single polling boundary used by LateUpdate and hardware
        // acceptance. A second poll in the same frame cannot consume an edge.
        public void PollMenuControls()
        {
            if (!isActiveAndEnabled || !IsMenuVisible || !focused || changedFrame == Time.frameCount ||
                handledInputFrame == Time.frameCount || flow == null) return;
            var input = ReleaseShellInput.ReadMenu().Command;
            if (input == ReleaseShellCommand.None) return;
            handledInputFrame = Time.frameCount;
            if (input == ReleaseShellCommand.Back && rendered?.Screen == ReleaseFrontEndScreen.Setup)
                TryBackHome(rendered);
            else if (rendered?.Screen == ReleaseFrontEndScreen.Home && input == ReleaseShellCommand.Activate)
                TryOpenSetup(rendered);
            else if (rendered?.Screen == ReleaseFrontEndScreen.Setup && choices.Count > 0)
            {
                if (input == ReleaseShellCommand.Previous || input == ReleaseShellCommand.Next)
                {
                    cursor = (cursor + (input == ReleaseShellCommand.Next ? 1 : choices.Count - 1)) % choices.Count;
                    PaintRows();
                }
                else if (input == ReleaseShellCommand.Left || input == ReleaseShellCommand.Right)
                    choices[cursor].Change?.Invoke(input == ReleaseShellCommand.Right ? 1 : -1);
                else if (input == ReleaseShellCommand.Activate)
                {
                    var choice = choices[cursor];
                    if (choice.Activate != null) choice.Activate();
                    else choice.Change?.Invoke(1);
                }
            }
        }

        // These methods are the presenter boundary, also exercised by scene
        // acceptance tests. They accept the exact rendered state token.
        public bool TryOpenSetup(ReleaseFrontEndState expected) =>
            Apply(expected, () => flow.TryOpenSetup(expected), true);

        public bool TryConfigure(ReleaseFrontEndState expected, ReleaseMatchSetup candidate) =>
            Apply(expected, () => flow.TryConfigure(expected, candidate), false);

        public bool TryLaunch(ReleaseFrontEndState expected) =>
            Apply(expected, () => flow.TryLaunch(expected), true);

        public bool TryBackHome(ReleaseFrontEndState expected) =>
            Apply(expected, () => flow.TryBackHome(expected), true);

        private bool Apply(ReleaseFrontEndState expected, Func<bool> transition, bool resetCursor)
        {
            if (!isActiveAndEnabled || !focused || flow == null || expected == null ||
                !ReferenceEquals(expected, rendered) || !ReferenceEquals(expected, flow.Current)) return false;
            if (!transition())
            {
                if (hint != null) hint.text = flow.LastError;
                return false;
            }
            if (resetCursor) cursor = 0;
            changedFrame = Time.frameCount;
            SyncScreen();
            return true;
        }

        private void SyncScreen()
        {
            var state = flow?.Current;
            bool inMatch = state != null && (state.Screen == ReleaseFrontEndScreen.Match ||
                state.Screen == ReleaseFrontEndScreen.Results);
            if (inMatch)
            {
                canvasObject.SetActive(false);
                if (!matchView.enabled) matchView.enabled = true;
                rendered = null;
                return;
            }

            if (matchView.enabled) matchView.enabled = false;
            canvasObject.SetActive(true);
            if (state == null)
            {
                header.text = "Release startup unavailable";
                hint.text = startupError ?? "No front-end state.";
                home.Object.SetActive(false);
                foreach (var row in rows) SetRow(row, false);
                return;
            }
            if (!ReferenceEquals(rendered, state))
            {
                if (rendered == null || rendered.Screen != state.Screen) cursor = 0;
                rendered = state;
                changedFrame = Time.frameCount;
                RenderMenu(state);
            }
        }

        private void RenderMenu(ReleaseFrontEndState state)
        {
            bool setup = state.Screen == ReleaseFrontEndScreen.Setup;
            header.text = setup ? "MATCH SETUP" : "STRIKE KINGS";
            home.Object.SetActive(!setup);
            home.Text.text = "PLAY";
            home.Pointer.Click = mouse => { if (Connected(mouse)) TryOpenSetup(state); };
            choices.Clear();
            firstDetails.text = secondDetails.text = "";
            hint.text = setup ? "↑/↓ or D-pad: select    ←/→: change    Enter / South: action    Esc / East: back"
                : "Enter / South or click Play";
            if (setup)
            {
                var c = state.Setup;
                Add("Mode   •   " + (c.Mode == MatchMode.PlayerVsAI ? "Player vs AI" : "Local multiplayer"),
                    d => TryConfigure(state, c.WithMode(c.Mode == MatchMode.PlayerVsAI ?
                        MatchMode.LocalPlayerVsPlayer : MatchMode.PlayerVsAI)));
                var schemes = c.Mode == MatchMode.PlayerVsAI
                    ? new[] { MatchInputScheme.KeyboardMouse, MatchInputScheme.Gamepad }
                    : new[] { MatchInputScheme.SharedKeyboardMouse, MatchInputScheme.TwoGamepads,
                        MatchInputScheme.MixedKeyboardMouseAndGamepad };
                Add("Input   •   " + SchemeName(c.InputScheme), d => TryConfigure(state,
                    c.With(inputScheme: Cycle(schemes, c.InputScheme, d))));
                if (c.Mode == MatchMode.PlayerVsAI)
                {
                    var difficulty = new[] { AIDifficulty.Easy, AIDifficulty.Medium, AIDifficulty.Hard };
                    Add("Difficulty   •   " + c.Difficulty, d => TryConfigure(state,
                        c.With(difficulty: Cycle(difficulty, c.Difficulty, d))));
                    Add("Human seat   •   Player " + (c.HumanSeat + 1), d => TryConfigure(state,
                        c.With(humanSeat: 1 - c.HumanSeat)));
                }
                else if (c.InputScheme == MatchInputScheme.MixedKeyboardMouseAndGamepad)
                    Add("Keyboard seat   •   Player " + (c.KeyboardOnSecondSeat ? 2 : 1),
                        d => TryConfigure(state, c.With(keyboardOnSecondSeat: !c.KeyboardOnSecondSeat)));
                var ids = flow.Fighters.Select(f => f.FighterId).ToArray();
                var one = flow.Fighters.First(f => f.FighterId == c.PlayerOneFighterId);
                var two = flow.Fighters.First(f => f.FighterId == c.PlayerTwoFighterId);
                Add("Player 1   •   " + one.DisplayName, d => TryConfigure(state,
                    c.With(playerOneFighterId: Cycle(ids, c.PlayerOneFighterId, d))));
                Add("Player 2   •   " + two.DisplayName, d => TryConfigure(state,
                    c.With(playerTwoFighterId: Cycle(ids, c.PlayerTwoFighterId, d))));
                Add("Seed   •   " + c.Seed, d => TryConfigure(state, c.With(seed: unchecked(c.Seed + d))));
                Add("Analytics   •   " + (c.CaptureAnalytics ? "On" : "Off"),
                    d => TryConfigure(state, c.With(captureAnalytics: !c.CaptureAnalytics)));
                AddAction("START MATCH", () => TryLaunch(state));
                AddAction("BACK", () => TryBackHome(state));
                firstDetails.text = FighterText("PLAYER 1", one);
                secondDetails.text = FighterText("PLAYER 2", two);
            }
            cursor = Mathf.Clamp(cursor, 0, Mathf.Max(0, choices.Count - 1));
            PaintRows();
        }

        private void Add(string text, Action<int> change) => choices.Add(new MenuChoice { Label = text, Change = change });
        private void AddAction(string text, Action activate) => choices.Add(new MenuChoice { Label = text, Activate = activate });

        private void PaintRows()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                bool show = i < choices.Count;
                SetRow(row, show);
                if (!show) continue;
                int index = i;
                var choice = choices[index];
                row.Value.Text.text = choice.Label;
                row.Value.Image.color = index == cursor ? new Color(0.12f, 0.39f, 0.54f, 1f)
                    : new Color(0.12f, 0.17f, 0.22f, 1f);
                row.Previous.Object.SetActive(choice.Change != null);
                row.Next.Object.SetActive(choice.Change != null);
                row.Value.Pointer.Click = mouse => { if (Connected(mouse)) InvokeChoice(index, choice, 1); };
                row.Previous.Pointer.Click = mouse => { if (Connected(mouse)) InvokeChoice(index, choice, -1); };
                row.Next.Pointer.Click = mouse => { if (Connected(mouse)) InvokeChoice(index, choice, 1); };
            }
        }

        private void InvokeChoice(int index, MenuChoice expected, int direction)
        {
            if (!focused || !IsMenuVisible || index < 0 || index >= choices.Count ||
                !ReferenceEquals(expected, choices[index])) return;
            cursor = index;
            if (expected.Activate != null) expected.Activate();
            else expected.Change?.Invoke(direction);
        }

        private static bool Connected(InputDevice d) => d != null && d.added && d.enabled;
        private static T Cycle<T>(T[] values, T current, int d)
        {
            int index = Array.IndexOf(values, current);
            return values[(Math.Max(0, index) + (d < 0 ? values.Length - 1 : 1)) % values.Length];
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

        private static string FighterText(string seat, ReleaseFighterMenuEntry fighter) =>
            seat + "\n" + fighter.DisplayName + "  •  " + fighter.StartingDurability +
            " durability\n\n" + fighter.AbilityDescription;

        private void Build()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            canvasObject = new GameObject("Release Front End Canvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            if (EventSystem.current == null && UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null)
            {
                ownedEventSystem = new GameObject("Release Menu Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
                ownedEventSystem.transform.SetParent(transform, false);
                var module = ownedEventSystem.GetComponent<InputSystemUIInputModule>();
                if (module.actionsAsset == null) module.AssignDefaultActions();
            }
            Transform root = canvasObject.transform;
            var background = Rect(root, "Background", 0, 0, 1, 1).gameObject.AddComponent<Image>();
            background.color = new Color(0.045f, 0.07f, 0.10f, 1f);
            background.raycastTarget = false;
            header = Label(root, "Header", 0.03f, 0.88f, 0.97f, 0.98f, 36);
            home = MakeCell(root, "Play", 0.32f, 0.42f, 0.68f, 0.55f, 28);
            for (int i = 0; i < 10; i++)
            {
                float top = 0.85f - i * 0.075f;
                float bottom = top - 0.065f;
                var row = new Row
                {
                    Previous = MakeCell(root, "Previous " + i, 0.04f, bottom, 0.10f, top, 22),
                    Value = MakeCell(root, "Choice " + i, 0.105f, bottom, 0.61f, top, 21),
                    Next = MakeCell(root, "Next " + i, 0.615f, bottom, 0.675f, top, 22)
                };
                row.Previous.Text.text = "‹";
                row.Next.Text.text = "›";
                rows.Add(row);
            }
            firstDetails = Label(root, "Player 1 details", 0.70f, 0.50f, 0.96f, 0.85f, 20);
            secondDetails = Label(root, "Player 2 details", 0.70f, 0.12f, 0.96f, 0.47f, 20);
            firstDetails.alignment = secondDetails.alignment = TextAnchor.UpperLeft;
            hint = Label(root, "Controls", 0.03f, 0.015f, 0.97f, 0.08f, 16);
        }

        private static void SetRow(Row row, bool active)
        {
            row.Value.Object.SetActive(active);
            row.Previous.Object.SetActive(active);
            row.Next.Object.SetActive(active);
        }

        private static RectTransform Rect(Transform parent, string name, float x0, float y0, float x1, float y1)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(x0, y0);
            rect.anchorMax = new Vector2(x1, y1);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private Text Label(Transform parent, string name, float x0, float y0, float x1, float y1, int size)
        {
            var text = Rect(parent, name, x0, y0, x1, y1).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 11;
            text.resizeTextMaxSize = size;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }

        private Cell MakeCell(Transform parent, string name, float x0, float y0, float x1, float y1, int size)
        {
            var rect = Rect(parent, name, x0, y0, x1, y1);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.12f, 0.17f, 0.22f, 1f);
            return new Cell
            {
                Object = rect.gameObject, Image = image,
                Text = Label(rect, "Label", 0.03f, 0.04f, 0.97f, 0.96f, size),
                Pointer = rect.gameObject.AddComponent<ReleasePointerControl>()
            };
        }
    }
}
