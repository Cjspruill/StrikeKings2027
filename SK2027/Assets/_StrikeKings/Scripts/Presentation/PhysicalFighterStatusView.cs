using System;
using System.Text;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;

namespace StrikeKings.Presentation
{
    // Detached, public-only display data. No card identities, effect runtime
    // objects, private reactions, inferred duration, or gameplay authority.
    public sealed class PhysicalFighterStatus
    {
        public int PlayerId { get; }
        public int Durability { get; }
        public int MaxDurability { get; }
        public float DurabilityFraction => MaxDurability > 0
            ? Mathf.Clamp01((float)Durability / MaxDurability) : 0f;
        public SpecialType? ActiveSpecial { get; }
        public FinisherType? ActiveFinisher { get; }
        public bool IsTurnOwner { get; }
        public bool IsWinner { get; }

        internal PhysicalFighterStatus(ReleaseSceneBoardParticipant participant, PresentationBoardSnapshot board)
        {
            PlayerId = participant.PlayerId;
            Durability = participant.Durability;
            MaxDurability = participant.MaxDurability;
            ActiveSpecial = participant.ActiveSpecial;
            ActiveFinisher = participant.ActiveFinisher;
            IsTurnOwner = board.Status == MatchStatus.Active && board.ActivePlayerId == PlayerId;
            IsWinner = board.Status == MatchStatus.Completed && board.WinnerPlayerId == PlayerId;
        }

        public string DurabilityText => Durability + " / " + MaxDurability +
            (IsWinner ? "\nWINNER" : IsTurnOwner ? "\nACTIVE TURN" : "");

        public string SpecialText => ActiveSpecial.HasValue ? "Special: " + Humanize(ActiveSpecial.Value.ToString()) : "";
        public string FinisherText => ActiveFinisher.HasValue ? "Finisher: " + Humanize(ActiveFinisher.Value.ToString()) : "";

        private static string Humanize(string value)
        {
            var result = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                if (i > 0 && char.IsUpper(value[i]) && !char.IsUpper(value[i - 1])) result.Append(' ');
                result.Append(value[i]);
            }
            return result.ToString();
        }
    }

    // Renders the board's exact already-applied public frame only. No event
    // replay, input claim, direct host read, clock, or rule calculations.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhysicalEnergyBoardView))]
    [DefaultExecutionOrder(46)]
    public sealed class PhysicalFighterStatusView : MonoBehaviour
    {
        private sealed class SeatVisual
        {
            public Transform FighterRoot;
            public Transform EffectRoot;
            public TextMesh Durability;
            public TextMesh Special;
            public TextMesh Finisher;
            public Transform Fill;
            public PhysicalFighterStatus Status;
        }

        private const float MeterWidth = 1.16f;
        private readonly SeatVisual[] seats = { new SeatVisual(), new SeatVisual() };
        [SerializeField] private bool renderStatus = true;
        private PhysicalEnergyBoardView board;
        private PresentationFrame applied;
        private bool focused = true;

        public PresentationFrame AppliedFrame => isActiveAndEnabled && focused && renderStatus &&
            board != null && board.PublicZonesCurrent && applied != null &&
            ReferenceEquals(applied, board.AppliedFrame) ? applied : null;

        public bool TryGetStatus(int seatIndex, out PhysicalFighterStatus status)
        {
            status = null;
            if (AppliedFrame == null || seatIndex < 0 || seatIndex >= seats.Length) return false;
            status = seats[seatIndex].Status;
            return status != null;
        }

        public void SetRenderStatus(bool enabled)
        {
            if (renderStatus == enabled) return;
            renderStatus = enabled;
            ClearOwnedVisuals();
        }

        private void LateUpdate() => RefreshNow();
        private void OnDisable() => ClearOwnedVisuals();
        private void OnApplicationFocus(bool hasFocus)
        {
            focused = hasFocus;
            if (!focused) ClearOwnedVisuals();
        }

        public bool RefreshNow()
        {
            if (board == null) board = GetComponent<PhysicalEnergyBoardView>();
            var frame = isActiveAndEnabled && focused && renderStatus &&
                board != null && board.PublicZonesCurrent ? board.AppliedFrame : null;
            var layout = board != null ? board.SourceLayout : null;
            if (frame == null || layout == null || layout.PresentationCamera == null ||
                !layout.TryGetAnchor(TabletopAnchorRole.SeatOneFighter, out var fighterOne) ||
                !layout.TryGetAnchor(TabletopAnchorRole.SeatTwoFighter, out var fighterTwo) ||
                !layout.TryGetAnchor(TabletopAnchorRole.SeatOneEffects, out var effectOne) ||
                !layout.TryGetAnchor(TabletopAnchorRole.SeatTwoEffects, out var effectTwo))
            {
                ClearOwnedVisuals();
                return false;
            }

            if (applied != null && !ReferenceEquals(applied.Generation, frame.Generation))
                ClearOwnedVisuals();

            var surface = layout.transform.Find("Environment/Table")?.GetComponent<Renderer>();
            var shared = surface != null ? surface.sharedMaterial : null;
            ApplySeat(seats[0], frame.Board.PlayerOne.PublicState, frame.Board, fighterOne, effectOne,
                layout.PresentationCamera.transform.rotation, shared);
            ApplySeat(seats[1], frame.Board.PlayerTwo.PublicState, frame.Board, fighterTwo, effectTwo,
                layout.PresentationCamera.transform.rotation, shared);
            applied = frame;
            return AppliedFrame != null;
        }

        private static void ApplySeat(SeatVisual seat, ReleaseSceneBoardParticipant participant,
            PresentationBoardSnapshot publicBoard, Transform fighterAnchor, Transform effectAnchor,
            Quaternion cameraRotation, Material shared)
        {
            if (seat.FighterRoot == null || seat.EffectRoot == null ||
                seat.FighterRoot.parent != fighterAnchor || seat.EffectRoot.parent != effectAnchor ||
                seat.Durability == null || seat.Fill == null || seat.Special == null || seat.Finisher == null)
            {
                ClearSeat(seat);
                seat.FighterRoot = Child(fighterAnchor, "Public fighter status");
                seat.FighterRoot.localPosition = new Vector3(0, 0.04f, -0.70f);
                Cube(seat.FighterRoot, "Durability track", new Vector3(0, 0.015f, 0),
                    new Vector3(MeterWidth, 0.025f, 0.14f), shared, new Color(0.15f, 0.18f, 0.22f));
                seat.Fill = Cube(seat.FighterRoot, "Durability fill", new Vector3(0, 0.034f, 0),
                    new Vector3(MeterWidth, 0.025f, 0.12f), shared, new Color(0.30f, 0.73f, 0.46f));
                seat.Durability = Label(seat.FighterRoot, "Durability readout", new Vector3(0, 0.22f, 0), Color.white);
                seat.EffectRoot = Child(effectAnchor, "Public effect status");
                seat.Special = Label(seat.EffectRoot, "Active special", new Vector3(0, 0.12f, -0.18f),
                    new Color(0.55f, 0.83f, 1f));
                seat.Finisher = Label(seat.EffectRoot, "Active finisher", new Vector3(0, 0.12f, 0.18f),
                    new Color(1f, 0.72f, 0.38f));
            }

            var prior = seat.Status;
            if (prior == null || prior.PlayerId != participant.PlayerId ||
                prior.Durability != participant.Durability || prior.MaxDurability != participant.MaxDurability ||
                prior.ActiveSpecial != participant.ActiveSpecial || prior.ActiveFinisher != participant.ActiveFinisher ||
                prior.IsTurnOwner != (publicBoard.Status == MatchStatus.Active && publicBoard.ActivePlayerId == participant.PlayerId) ||
                prior.IsWinner != (publicBoard.Status == MatchStatus.Completed && publicBoard.WinnerPlayerId == participant.PlayerId))
            {
                var status = new PhysicalFighterStatus(participant, publicBoard);
                seat.Status = status;
                seat.Durability.text = status.DurabilityText;
                seat.Durability.color = status.IsWinner ? new Color(1f, 0.83f, 0.45f) :
                    status.IsTurnOwner ? new Color(0.68f, 1f, 0.75f) : Color.white;
                float width = MeterWidth * status.DurabilityFraction;
                seat.Fill.localScale = new Vector3(width, 0.025f, 0.12f);
                seat.Fill.localPosition = new Vector3((width - MeterWidth) * 0.5f, 0.034f, 0);
                seat.Fill.gameObject.SetActive(width > 0f);
                seat.Special.text = status.SpecialText;
                seat.Finisher.text = status.FinisherText;
                seat.Special.gameObject.SetActive(status.ActiveSpecial.HasValue);
                seat.Finisher.gameObject.SetActive(status.ActiveFinisher.HasValue);
            }

            // Billboard text is readable from either seat. The physical meter
            // remains on the table in its designated seat's local orientation.
            seat.Durability.transform.rotation = cameraRotation;
            seat.Special.transform.rotation = cameraRotation;
            seat.Finisher.transform.rotation = cameraRotation;
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static TextMesh Label(Transform parent, string name, Vector3 position, Color color)
        {
            var child = Child(parent, name);
            child.localPosition = position;
            var label = child.gameObject.AddComponent<TextMesh>();
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 48;
            label.characterSize = 0.045f;
            label.color = color;
            label.richText = false;
            label.text = "";
            return label;
        }

        private static Transform Cube(Transform parent, string name, Vector3 position,
            Vector3 size, Material shared, Color color)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = size;
            var collider = obj.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                if (Application.isPlaying) Destroy(collider);
                else DestroyImmediate(collider);
            }
            var renderer = obj.GetComponent<Renderer>();
            if (shared != null) renderer.sharedMaterial = shared;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
            return obj.transform;
        }

        public void ClearOwnedVisuals()
        {
            applied = null;
            foreach (var seat in seats) ClearSeat(seat);
        }

        private static void ClearSeat(SeatVisual seat)
        {
            Retire(seat.FighterRoot);
            Retire(seat.EffectRoot);
            seat.FighterRoot = null;
            seat.EffectRoot = null;
            seat.Durability = null;
            seat.Special = null;
            seat.Finisher = null;
            seat.Fill = null;
            seat.Status = null;
        }

        private static void Retire(Transform root)
        {
            if (root == null) return;
            foreach (var label in root.GetComponentsInChildren<TextMesh>(true)) label.text = "";
            root.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(root.gameObject);
            else DestroyImmediate(root.gameObject);
        }
    }
}
