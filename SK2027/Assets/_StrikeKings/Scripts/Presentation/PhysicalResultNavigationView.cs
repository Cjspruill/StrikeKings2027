using System;
using System.Collections.Generic;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace StrikeKings.Presentation
{
    public enum PhysicalResultNavigationKind { Rematch, ReturnToSetup, ReturnHome }

    // Driver-owned exact terminal/navigation identity. No gameplay command.
    public sealed class PresentationResultBinding
    {
        public ReleaseSceneMatchResult Result { get; }
        public ReleaseFrontEndState FrontEndState { get; }
        public PresentationLifetimeToken FrontEndGeneration { get; }
        public bool CanReturnToMenus => FrontEndState != null;

        internal PresentationResultBinding(ReleaseSceneMatchResult result,
            ReleaseFrontEndState state, PresentationLifetimeToken generation)
        {
            Result = result;
            FrontEndState = state;
            FrontEndGeneration = generation;
        }
    }

    public sealed class PhysicalResultNavigationControl
    {
        public PhysicalResultNavigationKind Kind { get; }
        public string Label { get; }
        internal PhysicalResultNavigationControl(PhysicalResultNavigationKind kind, string label)
        {
            Kind = kind;
            Label = label;
        }
    }

    // Separate interactive strip; the result summary remains noninteractive.
    // No automatic input claim, gameplay ticks, scene loads or second host.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhysicalMatchResultView))]
    [DefaultExecutionOrder(49)]
    public sealed class PhysicalResultNavigationView : MonoBehaviour
    {
        [SerializeField] private bool renderNavigation = true;
        private PhysicalEnergyBoardView board;
        private PhysicalMatchResultView resultView;
        private PresentationResultBinding binding;
        private PhysicalMatchResult displayedResult;
        private PhysicalResultNavigationControl[] controls = Array.Empty<PhysicalResultNavigationControl>();
        private GameObject canvasObject;
        private Image[] backgrounds = Array.Empty<Image>();
        private int selected;
        private int boundFrame = -1;
        private int polledFrame = -1;
        private bool focused = true;

        private PresentationLifecycleDriver Driver => board != null ? board.SourceDriver : null;
        private PresentationResultBinding ReadBinding()
        {
            if (!isActiveAndEnabled || !focused || !renderNavigation || resultView == null ||
                !resultView.isActiveAndEnabled || Driver == null) return null;
            var next = Driver.CurrentResultNavigation;
            return next != null && ReferenceEquals(next.Result, resultView.AppliedResult) ? next : null;
        }

        private bool Current => binding != null && ReferenceEquals(binding, ReadBinding()) &&
            ReferenceEquals(displayedResult, resultView.CurrentResult);
        public PresentationResultBinding CurrentBinding => Current ? binding : null;
        public IReadOnlyList<PhysicalResultNavigationControl> Controls => Current
            ? Array.AsReadOnly(controls) : Array.Empty<PhysicalResultNavigationControl>();
        public int SelectedIndex => Current ? selected : -1;
        public Canvas ScreenCanvas => canvasObject != null ? canvasObject.GetComponent<Canvas>() : null;

        private void OnEnable() { focused = true; }
        private void OnDisable() => ClearOwnedVisuals();
        private void OnDestroy() => ClearOwnedVisuals();
        private void OnApplicationFocus(bool value)
        {
            focused = value;
            if (!value) ClearOwnedVisuals();
        }

        private void LateUpdate()
        {
            if (RefreshNow()) PollNavigation();
        }

        public void SetRenderNavigation(bool enabled)
        {
            if (renderNavigation == enabled) return;
            renderNavigation = enabled;
            ClearOwnedVisuals();
        }

        public bool RefreshNow()
        {
            if (board == null) board = GetComponent<PhysicalEnergyBoardView>();
            if (resultView == null) resultView = GetComponent<PhysicalMatchResultView>();
            var next = ReadBinding();
            if (next == null)
            {
                ClearOwnedVisuals();
                return false;
            }
            if (!ReferenceEquals(binding, next) || !ReferenceEquals(displayedResult, resultView.CurrentResult) ||
                canvasObject == null)
            {
                ClearOwnedVisuals();
                binding = next;
                displayedResult = resultView.CurrentResult;
                controls = next.CanReturnToMenus
                    ? new[] {
                        new PhysicalResultNavigationControl(PhysicalResultNavigationKind.Rematch, "Rematch"),
                        new PhysicalResultNavigationControl(PhysicalResultNavigationKind.ReturnToSetup, "Back to setup"),
                        new PhysicalResultNavigationControl(PhysicalResultNavigationKind.ReturnHome, "Main menu") }
                    : new[] { new PhysicalResultNavigationControl(PhysicalResultNavigationKind.Rematch, "Rematch") };
                boundFrame = Time.frameCount;
                if (!CreateCanvas())
                {
                    ClearOwnedVisuals();
                    return false;
                }
            }
            return Current;
        }

        public bool TryInvoke(PhysicalResultNavigationControl expected, InputDevice device)
        {
            if (expected == null || !RefreshNow() ||
                Array.IndexOf(controls, expected) < 0) return false;
            if (!Driver.TryNavigateResult(binding, expected.Kind, device)) return false;
            // Hide the old result and controls immediately; other tabletop
            // consumers will reconcile against the driver's new lifetime.
            ClearOwnedVisuals();
            resultView.RefreshNow();
            // A strict tabletop result action can switch screens outside
            // the composition's LateUpdate. Commit the visual handoff now
            // instead of leaving the old board/camera active for a frame.
            var composition = GetComponent<TabletopFrontEndComposition>();
            if (composition != null && composition.isActiveAndEnabled)
                composition.RefreshNow();
            return true;
        }

        // The shell already rejects ambiguous multiple edges. Only results
        // poll this menu; skip the binding frame to avoid a gameplay key
        // inherited from the final action or focus change.
        private void PollNavigation()
        {
            int frame = Time.frameCount;
            if (!Current || boundFrame == frame || polledFrame == frame) return;
            polledFrame = frame;
            var edge = ReleaseShellInput.ReadMenu();
            switch (edge.Command)
            {
                case ReleaseShellCommand.Previous:
                case ReleaseShellCommand.Left:
                    selected = (selected + controls.Length - 1) % controls.Length;
                    UpdateSelection();
                    break;
                case ReleaseShellCommand.Next:
                case ReleaseShellCommand.Right:
                    selected = (selected + 1) % controls.Length;
                    UpdateSelection();
                    break;
                case ReleaseShellCommand.Activate:
                    TryInvoke(controls[selected], edge.Device);
                    break;
                // Escape/B are intentionally not an implicit rematch or leave.
            }
        }

        private bool CreateCanvas()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) return false;
            canvasObject = new GameObject("Tabletop Result Navigation", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded && canvasObject.scene != gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(canvasObject, gameObject.scene);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 22;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var strip = Rect("Result actions", canvasObject.transform);
            strip.anchorMin = strip.anchorMax = new Vector2(0.5f, 0.5f);
            strip.pivot = new Vector2(0.5f, 0.5f);
            strip.sizeDelta = new Vector2(660, 64);
            strip.anchoredPosition = new Vector2(0, -146);
            backgrounds = new Image[controls.Length];
            for (int i = 0; i < controls.Length; i++)
            {
                var control = controls[i];
                var rect = Rect(control.Label, strip);
                rect.anchorMin = new Vector2((float)i / controls.Length, 0);
                rect.anchorMax = new Vector2((float)(i + 1) / controls.Length, 1);
                rect.offsetMin = new Vector2(4, 4);
                rect.offsetMax = new Vector2(-4, -4);
                backgrounds[i] = rect.gameObject.AddComponent<Image>();
                var pointer = rect.gameObject.AddComponent<ReleasePointerControl>();
                pointer.Click = mouse => TryInvoke(control, mouse);
                var label = Rect("Label", rect);
                label.anchorMin = Vector2.zero;
                label.anchorMax = Vector2.one;
                label.offsetMin = new Vector2(8, 3);
                label.offsetMax = new Vector2(-8, -3);
                var text = label.gameObject.AddComponent<Text>();
                text.font = font;
                text.fontSize = 23;
                text.fontStyle = FontStyle.Bold;
                text.alignment = TextAnchor.MiddleCenter;
                text.color = Color.white;
                text.text = control.Label;
                text.supportRichText = false;
                text.raycastTarget = false;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 12;
                text.resizeTextMaxSize = 23;
            }
            UpdateSelection();
            return true;
        }

        private void UpdateSelection()
        {
            for (int i = 0; i < backgrounds.Length; i++)
                if (backgrounds[i] != null)
                    backgrounds[i].color = i == selected ? new Color(0.33f, 0.24f, 0.09f, 1f) :
                        new Color(0.13f, 0.24f, 0.33f, 1f);
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return (RectTransform)child.transform;
        }

        public void ClearOwnedVisuals()
        {
            binding = null;
            displayedResult = null;
            controls = Array.Empty<PhysicalResultNavigationControl>();
            backgrounds = Array.Empty<Image>();
            selected = 0;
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
