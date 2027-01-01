using System;
using System.Text;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.UI;

namespace StrikeKings.Presentation
{
    // Public terminal-result projection. No live game or private card state.
    public sealed class PhysicalMatchResult
    {
        public Guid MatchId { get; }
        public MatchStatus Status { get; }
        public int? WinnerSeatIndex { get; }
        public string Headline { get; }
        public string ReasonText { get; }
        public string ProgressText { get; }
        public string PlayerOneText { get; }
        public string PlayerTwoText { get; }

        internal PhysicalMatchResult(ReleaseSceneMatchResult result)
        {
            MatchId = result.MatchId;
            Status = result.Status;
            WinnerSeatIndex = ResolveWinner(Status, result.WinnerPlayerId,
                result.PlayerOne?.PlayerId, result.PlayerTwo?.PlayerId);
            var winner = WinnerSeatIndex == 0 ? result.PlayerOne :
                WinnerSeatIndex == 1 ? result.PlayerTwo : null;
            Headline = Status == MatchStatus.Aborted ? "Match aborted" :
                WinnerSeatIndex.HasValue ? SeatName(WinnerSeatIndex.Value, winner) + " wins" : "Match complete";
            ReasonText = Status == MatchStatus.Completed && result.VictoryReason.HasValue
                ? Humanize(result.VictoryReason.Value.ToString()) : "";
            ProgressText = "Round " + result.RoundNumber + "  |  Turn " + result.TurnNumber;
            PlayerOneText = ParticipantText(0, result.PlayerOne);
            PlayerTwoText = ParticipantText(1, result.PlayerTwo);
        }

        // No default to Player 1, inferred draw, or winner for an aborted match.
        internal static int? ResolveWinner(MatchStatus status, int? winner, int? first, int? second)
        {
            if (status != MatchStatus.Completed || !winner.HasValue) return null;
            bool one = first == winner, two = second == winner;
            if (one == two) return null;
            return one ? 0 : 1;
        }

        private static string SeatName(int seat, ReleaseSceneParticipantView participant)
            => "P" + (seat + 1) + (string.IsNullOrWhiteSpace(participant?.FighterName)
                ? "" : " " + participant.FighterName);

        private static string ParticipantText(int seat, ReleaseSceneParticipantView participant)
            => SeatName(seat, participant) + (participant == null ? "\nDurability unavailable" :
                "\nDurability " + participant.Durability + " / " + participant.MaxDurability);

        private static string Humanize(string value)
        {
            var result = new StringBuilder();
            for (int i = 0; i < value.Length; i++)
            {
                if (i > 0 && char.IsUpper(value[i]) && !char.IsUpper(value[i - 1])) result.Append(' ');
                result.Append(value[i]);
            }
            return result.ToString();
        }
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhysicalEnergyBoardView))]
    [DefaultExecutionOrder(48)]
    public sealed class PhysicalMatchResultView : MonoBehaviour
    {
        [SerializeField] private bool renderResult = true;
        private PhysicalEnergyBoardView board;
        private ReleaseSceneMatchResult applied;
        private PhysicalMatchResult result;
        private GameObject canvasObject;
        private Text headline, detail, first, second;
        private bool focused = true;

        // Do not depend on a live board frame: the authoritative result
        // survives teardown. Front-end screens, when present, govern visibility.
        private ReleaseSceneMatchResult ReadResult()
        {
            if (!isActiveAndEnabled || !focused || !renderResult ||
                board == null || !board.isActiveAndEnabled || !board.RendersPublicZones ||
                board.SourceLayout == null || !board.SourceLayout.isActiveAndEnabled ||
                !board.SourceLayout.IsConfigured || board.SourceDriver == null)
                return null;
            var driver = board.SourceDriver;
            var terminal = driver.Result;
            if (terminal == null || (terminal.Status != MatchStatus.Completed &&
                terminal.Status != MatchStatus.Aborted)) return null;
            var frontEnd = driver.CurrentFrontEndState;
            if (frontEnd != null && (frontEnd.Screen != ReleaseFrontEndScreen.Results ||
                !ReferenceEquals(frontEnd.Result, terminal))) return null;
            return terminal;
        }

        public ReleaseSceneMatchResult AppliedResult => applied != null &&
            ReferenceEquals(applied, ReadResult()) ? applied : null;
        public PhysicalMatchResult CurrentResult => AppliedResult != null ? result : null;
        public Canvas ScreenCanvas => canvasObject != null ? canvasObject.GetComponent<Canvas>() : null;

        public void SetRenderResult(bool enabled)
        {
            if (renderResult == enabled) return;
            renderResult = enabled;
            ClearOwnedVisuals();
        }

        private void LateUpdate() => RefreshNow();
        private void OnDisable() => ClearOwnedVisuals();
        private void OnDestroy() => ClearOwnedVisuals();
        private void OnApplicationFocus(bool value)
        {
            focused = value;
            if (!value) ClearOwnedVisuals();
        }

        public bool RefreshNow()
        {
            if (board == null) board = GetComponent<PhysicalEnergyBoardView>();
            var terminal = ReadResult();
            if (terminal == null)
            {
                ClearOwnedVisuals();
                return false;
            }
            if (applied != null && !ReferenceEquals(applied, terminal)) ClearOwnedVisuals();
            if (!EnsureCanvas())
            {
                ClearOwnedVisuals();
                return false;
            }
            if (!ReferenceEquals(applied, terminal) || result == null)
            {
                result = new PhysicalMatchResult(terminal);
                headline.text = result.Headline;
                detail.text = string.IsNullOrEmpty(result.ReasonText) ? result.ProgressText :
                    result.ReasonText + "  |  " + result.ProgressText;
                first.text = result.PlayerOneText;
                second.text = result.PlayerTwoText;
                first.color = result.WinnerSeatIndex == 0 ? WinnerColor : Color.white;
                second.color = result.WinnerSeatIndex == 1 ? WinnerColor : Color.white;
                applied = terminal;
            }
            if (!canvasObject.activeSelf) canvasObject.SetActive(true);
            return AppliedResult != null;
        }

        private Color WinnerColor => new Color(1f, 0.83f, 0.45f);

        private bool EnsureCanvas()
        {
            if (canvasObject != null && headline != null && detail != null && first != null && second != null)
                return true;
            ClearOwnedVisuals();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) return false;

            canvasObject = new GameObject("Tabletop Match Result", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded && canvasObject.scene != gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(canvasObject, gameObject.scene);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 21;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var group = canvasObject.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            var panel = Rect("Result panel", canvasObject.transform);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(660, 208);
            var background = panel.gameObject.AddComponent<Image>();
            background.color = new Color(0.07f, 0.10f, 0.15f, 0.97f);
            background.raycastTarget = false;
            headline = Label(panel, "Outcome", font, 36, WinnerColor,
                new Vector2(0, 0.67f), Vector2.one, FontStyle.Bold);
            detail = Label(panel, "Reason and progress", font, 20, new Color(0.73f, 0.82f, 0.92f),
                new Vector2(0, 0.47f), new Vector2(1, 0.67f), FontStyle.Normal);
            first = Label(panel, "Player one", font, 24, Color.white,
                Vector2.zero, new Vector2(0.5f, 0.47f), FontStyle.Normal);
            second = Label(panel, "Player two", font, 24, Color.white,
                new Vector2(0.5f, 0), new Vector2(1, 0.47f), FontStyle.Normal);
            canvasObject.SetActive(false);
            return true;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return (RectTransform)child.transform;
        }

        private static Text Label(RectTransform parent, string name, Font font, int size, Color color,
            Vector2 min, Vector2 max, FontStyle style)
        {
            var rect = Rect(name, parent);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = new Vector2(8, 2);
            rect.offsetMax = new Vector2(-8, -2);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 12;
            text.resizeTextMaxSize = size;
            text.text = "";
            return text;
        }

        public void ClearOwnedVisuals()
        {
            applied = null;
            result = null;
            if (headline != null) headline.text = "";
            if (detail != null) detail.text = "";
            if (first != null) first.text = "";
            if (second != null) second.text = "";
            if (canvasObject != null)
            {
                canvasObject.SetActive(false);
                if (Application.isPlaying) Destroy(canvasObject);
                else DestroyImmediate(canvasObject);
            }
            canvasObject = null;
            headline = detail = first = second = null;
        }
    }
}
