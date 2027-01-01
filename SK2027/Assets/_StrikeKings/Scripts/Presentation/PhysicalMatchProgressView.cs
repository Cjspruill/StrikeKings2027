using StrikeKings.Core;
using UnityEngine;
using UnityEngine.UI;

namespace StrikeKings.Presentation
{
    // A detached, public-only progress readout. The board is the authority;
    // neither camera selection nor private decision ownership affects it.
    public sealed class PhysicalMatchProgress
    {
        public int RoundNumber { get; }
        public int TurnNumber { get; }
        public MatchStatus Status { get; }
        public MatchPhase Phase { get; }
        public int? ActiveSeatIndex { get; }
        public int? WinnerSeatIndex { get; }
        public string ActiveFighterName { get; }
        public string WinnerFighterName { get; }
        public string RoundTurnText { get; }
        public string DetailText { get; }
        public TurnClockDisplay Clock { get; }

        internal PhysicalMatchProgress(PresentationBoardSnapshot board, TurnClockSnapshot? turnClock = null)
        {
            RoundNumber = board.RoundNumber;
            TurnNumber = board.TurnNumber;
            Status = board.Status;
            Phase = board.Phase;
            Clock = TurnClockDisplay.Create(board.MatchId, board.TurnNumber, board.Status,
                TurnClockDisplay.FilterForBoard(board, turnClock));
            if (Status == MatchStatus.Active)
            {
                ActiveSeatIndex = SeatOf(board, board.ActivePlayerId);
                ActiveFighterName = NameOf(board, ActiveSeatIndex);
            }
            if (Status == MatchStatus.Completed)
            {
                WinnerSeatIndex = SeatOf(board, board.WinnerPlayerId);
                WinnerFighterName = NameOf(board, WinnerSeatIndex);
            }

            RoundTurnText = "Round " + RoundNumber + "  |  Turn " + TurnNumber;
            if (Status == MatchStatus.Completed)
                DetailText = WinnerSeatIndex.HasValue
                    ? "Match complete  |  " + SeatLabel(WinnerSeatIndex, WinnerFighterName) + " wins"
                    : "Match complete";
            else if (Status == MatchStatus.Aborted)
                DetailText = "Match aborted";
            else
                DetailText = ActiveSeatIndex.HasValue
                    ? SeatLabel(ActiveSeatIndex, ActiveFighterName) + "  |  " + PhaseLabel(Phase)
                    : PhaseLabel(Phase);
        }

        public static string PhaseLabel(MatchPhase phase)
        {
            switch (phase)
            {
                case MatchPhase.BeginDraw: return "Draw";
                case MatchPhase.EnergyPlacement: return "Energy placement";
                case MatchPhase.Attack: return "Attack";
                case MatchPhase.Cleanup: return "Cleanup";
                case MatchPhase.End: return "End turn";
                default: return "Waiting for match";
            }
        }

        // Never turn a missing/unknown runtime participant ID into seat zero.
        private static int? SeatOf(PresentationBoardSnapshot board, int? playerId)
        {
            if (!playerId.HasValue) return null;
            if (board.PlayerOne.PlayerId == playerId.Value) return 0;
            if (board.PlayerTwo.PlayerId == playerId.Value) return 1;
            return null;
        }

        private static string NameOf(PresentationBoardSnapshot board, int? seat)
            => seat == 0 ? board.PlayerOne.PublicState.FighterName :
               seat == 1 ? board.PlayerTwo.PublicState.FighterName : null;

        private static string SeatLabel(int? seat, string name)
            => "P" + (seat.Value + 1) + (string.IsNullOrWhiteSpace(name) ? "" : " " + name);
    }

    // Noninteractive screen-space information only. Does not create a
    // raycaster/EventSystem, read decisions, or calculate the turn timer.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhysicalEnergyBoardView))]
    [DefaultExecutionOrder(47)]
    public sealed class PhysicalMatchProgressView : MonoBehaviour
    {
        [SerializeField] private bool renderProgress = true;
        private PhysicalEnergyBoardView board;
        private PresentationFrame applied;
        private PhysicalMatchProgress progress;
        private GameObject canvasObject;
        private Text roundTurn;
        private Text detail;
        private RectTransform panel;
        private RectTransform clockPanel;
        private Text clockTime;
        private Text clockStatus;
        private bool? clockVisible;
        private bool focused = true;

        public PresentationFrame AppliedFrame => isActiveAndEnabled && focused && renderProgress &&
            board != null && board.PublicZonesCurrent && applied != null &&
            ReferenceEquals(applied, board.AppliedFrame) ? applied : null;
        public PhysicalMatchProgress CurrentProgress => AppliedFrame != null ? progress : null;
        public Canvas ScreenCanvas => canvasObject != null ? canvasObject.GetComponent<Canvas>() : null;

        public void SetRenderProgress(bool enabled)
        {
            if (renderProgress == enabled) return;
            renderProgress = enabled;
            ClearOwnedVisuals();
        }

        private void LateUpdate() => RefreshNow();
        private void OnDisable() => ClearOwnedVisuals();
        private void OnDestroy() => ClearOwnedVisuals();
        private void OnApplicationFocus(bool hasFocus)
        {
            focused = hasFocus;
            if (!focused) ClearOwnedVisuals();
        }

        public bool RefreshNow()
        {
            if (board == null) board = GetComponent<PhysicalEnergyBoardView>();
            var frame = isActiveAndEnabled && focused && renderProgress &&
                board != null && board.PublicZonesCurrent ? board.AppliedFrame : null;
            if (frame == null)
            {
                ClearOwnedVisuals();
                return false;
            }

            if (applied != null && !ReferenceEquals(applied.Generation, frame.Generation))
                ClearOwnedVisuals();
            if (!EnsureCanvas())
            {
                ClearOwnedVisuals();
                return false;
            }

            if (!ReferenceEquals(applied, frame) || progress == null)
            {
                var next = new PhysicalMatchProgress(frame.Board, frame.TurnClock);
                // Avoid invalidating text meshes/layout for identical captures.
                if (roundTurn.text != next.RoundTurnText) roundTurn.text = next.RoundTurnText;
                if (detail.text != next.DetailText) detail.text = next.DetailText;
                RenderClock(next.Clock);
                progress = next;
                applied = frame;
            }
            if (!canvasObject.activeSelf) canvasObject.SetActive(true);
            return AppliedFrame != null;
        }

        private bool EnsureCanvas()
        {
            if (canvasObject != null && roundTurn != null && detail != null &&
                panel != null && clockPanel != null && clockTime != null && clockStatus != null) return true;
            RetireCanvas();
            // Same built-in font as the existing tabletop action controls.
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) return false;
            canvasObject = new GameObject("Tabletop Match Progress", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded && canvasObject.scene != gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(canvasObject, gameObject.scene);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 19; // action controls retain their separate order 20
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var group = canvasObject.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            panel = Rect("Progress panel", canvasObject.transform);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
            panel.pivot = new Vector2(0.5f, 1f);
            panel.anchoredPosition = new Vector2(0, -16);
            panel.sizeDelta = new Vector2(560, 76);
            var background = panel.gameObject.AddComponent<Image>();
            background.color = new Color(0.07f, 0.10f, 0.15f, 0.94f);
            background.raycastTarget = false;

            roundTurn = Label(panel, "Round and turn", font, 18, new Color(0.73f, 0.82f, 0.92f),
                new Vector2(0f, 0.54f), Vector2.one, FontStyle.Normal);
            detail = Label(panel, "Phase and turn owner", font, 24, Color.white,
                Vector2.zero, new Vector2(1f, 0.54f), FontStyle.Bold);

            clockPanel = Rect("Turn clock", panel);
            clockPanel.anchorMin = new Vector2(0.72f, 0);
            clockPanel.anchorMax = Vector2.one;
            clockPanel.offsetMin = clockPanel.offsetMax = Vector2.zero;
            var clockBackground = clockPanel.gameObject.AddComponent<Image>();
            clockBackground.color = new Color(0.10f, 0.15f, 0.21f, 0.98f);
            clockBackground.raycastTarget = false;
            clockStatus = Label(clockPanel, "Turn clock status", font, 16, Color.white,
                new Vector2(0, 0.62f), Vector2.one, FontStyle.Normal);
            clockTime = Label(clockPanel, "Turn clock time", font, 34, Color.white,
                Vector2.zero, new Vector2(1, 0.62f), FontStyle.Bold);
            clockPanel.gameObject.SetActive(false);
            clockVisible = null;
            canvasObject.SetActive(false);
            // Force the next capture to populate a newly created canvas even
            // if a scene tool destroyed the old visual during the same frame.
            applied = null;
            progress = null;
            return true;
        }

        private void RenderClock(TurnClockDisplay clock)
        {
            bool visible = clock != null;
            if (clockVisible != visible)
            {
                clockVisible = visible;
                // Preserve the established center placement and two-row
                // height. Widen only while a live timer is available.
                panel.sizeDelta = new Vector2(visible ? 720 : 560, 76);
                float edge = visible ? 0.72f : 1f;
                roundTurn.rectTransform.anchorMax = new Vector2(edge, 1f);
                detail.rectTransform.anchorMax = new Vector2(edge, 0.54f);
                clockPanel.gameObject.SetActive(visible);
            }

            if (!visible)
            {
                if (clockTime.text.Length != 0) clockTime.text = "";
                if (clockStatus.text.Length != 0) clockStatus.text = "";
                return;
            }

            if (clockTime.text != clock.TimeText) clockTime.text = clock.TimeText;
            if (clockStatus.text != clock.StatusText) clockStatus.text = clock.StatusText;
            Color tone;
            switch (clock.Tone)
            {
                case TurnClockDisplayTone.Warning: tone = new Color(1f, 0.77f, 0.35f); break;
                case TurnClockDisplayTone.Critical:
                case TurnClockDisplayTone.Expired: tone = new Color(1f, 0.40f, 0.37f); break;
                case TurnClockDisplayTone.Paused: tone = new Color(0.65f, 0.82f, 1f); break;
                default: tone = Color.white; break;
            }
            if (clockTime.color != tone) clockTime.color = tone;
            if (clockStatus.color != tone) clockStatus.color = tone;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return (RectTransform)child.transform;
        }

        private static Text Label(RectTransform parent, string name, Font font, int size, Color color,
            Vector2 anchorMin, Vector2 anchorMax, FontStyle style)
        {
            var rect = Rect(name, parent);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = new Vector2(8, 1);
            rect.offsetMax = new Vector2(-8, -1);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 12;
            text.resizeTextMaxSize = size;
            text.text = "";
            return text;
        }

        public void ClearOwnedVisuals()
        {
            applied = null;
            progress = null;
            RetireCanvas();
        }

        private void RetireCanvas()
        {
            if (roundTurn != null) roundTurn.text = "";
            if (detail != null) detail.text = "";
            if (clockTime != null) clockTime.text = "";
            if (clockStatus != null) clockStatus.text = "";
            if (canvasObject != null)
            {
                canvasObject.SetActive(false);
                if (Application.isPlaying) Destroy(canvasObject);
                else DestroyImmediate(canvasObject);
            }
            canvasObject = null;
            roundTurn = detail = clockTime = clockStatus = null;
            panel = clockPanel = null;
            clockVisible = null;
        }
    }
}
