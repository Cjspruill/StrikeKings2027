using System;
using System.Collections.Generic;
using StrikeKings.Core;
using UnityEngine;

namespace StrikeKings.Presentation
{
    // Passive consumer of the board's exact applied public frame. No host
    // ticks, input claim, command dispatch, raw gameplay history, or RNG.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhysicalEnergyBoardView))]
    [DefaultExecutionOrder(45)]
    public sealed class PhysicalActionResolutionView : MonoBehaviour
    {
        private const double MotionSeconds = 0.32;
        private sealed class Sample
        {
            public PhysicalCardView View;
            public PhysicalCardBinding Binding;
            public PresentationEnergyCard Card;
            public Vector3 WorldPosition;
            public Vector3 Offset;
            public Vector3 Start;
            public double Started;
            public bool Moving;
            public bool Transfer;
        }

        private readonly PhysicalResolutionTimeline timeline = new PhysicalResolutionTimeline();
        private Dictionary<PresentationCardIdentity, Sample> samples =
            new Dictionary<PresentationCardIdentity, Sample>();
        private PhysicalEnergyBoardView board;
        private PresentationFrame applied;
        private TextMesh cueLabel;
        private TextMesh diceLabel;
        private readonly PhysicalDicePresentation dicePresentation = new PhysicalDicePresentation();
        private bool focused = true;
        [SerializeField] private bool renderResolution = true;

        public PresentationFrame AppliedFrame => isActiveAndEnabled && focused && renderResolution &&
            board != null && applied != null && ReferenceEquals(board.AppliedFrame, applied) ? applied : null;
        public int VisibleDiceCount => AppliedFrame != null ? dicePresentation.VisibleCount : 0;
        public int CueCount => AppliedFrame != null ? timeline.Recent.Count : 0;
        public int? FirstDie => AppliedFrame != null ? timeline.LastRoll?.FirstDie : null;
        public int? SecondDie => AppliedFrame != null ? timeline.LastRoll?.SecondDie : null;
        public int ActiveMotionCount
        {
            get
            {
                if (AppliedFrame == null) return 0;
                int count = 0;
                foreach (var sample in samples.Values)
                    if (sample.Moving) count++;
                return count;
            }
        }

        public void SetRenderResolution(bool enabled)
        {
            if (renderResolution == enabled) return;
            renderResolution = enabled;
            ClearOwnedVisuals();
        }

        private void LateUpdate() => RefreshNow(Time.unscaledTimeAsDouble);
        private void OnDisable() => ClearOwnedVisuals();
        private void OnApplicationFocus(bool hasFocus)
        {
            focused = hasFocus;
            if (!focused) ClearOwnedVisuals();
        }

        public bool RefreshNow(double now)
        {
            if (board == null) board = GetComponent<PhysicalEnergyBoardView>();
            var frame = isActiveAndEnabled && focused && renderResolution && board != null
                ? board.AppliedFrame : null;
            var layout = board != null ? board.SourceLayout : null;
            if (frame == null || layout == null || double.IsNaN(now) || double.IsInfinity(now) ||
                !layout.TryGetAnchor(TabletopAnchorRole.Combat, out var combat) ||
                !layout.TryGetAnchor(TabletopAnchorRole.Dice, out var dice))
            {
                ClearOwnedVisuals();
                return false;
            }
            if (!ReferenceEquals(applied, frame))
            {
                var result = timeline.Apply(frame.Generation, frame.Events, frame.RequiresBoardResync);
                if (result == ResolutionCapture.Invalid)
                {
                    ClearOwnedVisuals();
                    return false;
                }
                if (result == ResolutionCapture.Baseline)
                {
                    ClearSamples();
                    dicePresentation.Clear();
                }
                var next = new Dictionary<PresentationCardIdentity, Sample>();
                Collect(frame.Board.PlayerOne.EnergyCards, next, result, now, layout.transform.up);
                Collect(frame.Board.PlayerTwo.EnergyCards, next, result, now, layout.transform.up);
                Collect(frame.Board.PlayerOne.ObservedDiscardEnergyCards, next, result, now, layout.transform.up);
                Collect(frame.Board.PlayerTwo.ObservedDiscardEnergyCards, next, result, now, layout.transform.up);
                foreach (var prior in samples)
                    if (!next.TryGetValue(prior.Key, out var current) || !ReferenceEquals(prior.Value, current))
                        Restore(prior.Value);
                samples = next;
                applied = frame;
            }

            foreach (var sample in samples.Values)
            {
                if (!sample.Moving) continue;
                float t = Mathf.Clamp01((float)((now - sample.Started) / MotionSeconds));
                float eased = t * t * (3f - 2f * t);
                var target = sample.View != null ? sample.View.transform.position : sample.WorldPosition;
                var offset = Vector3.Lerp(sample.Start, target, eased) - target;
                if (sample.Transfer) offset += layout.transform.up * (Mathf.Sin(t * Mathf.PI) * 0.22f);
                if (t >= 1f || sample.View == null || !sample.View.TrySetPublicMotion(sample.Binding, offset))
                {
                    Restore(sample);
                    sample.Moving = false;
                    offset = Vector3.zero;
                }
                sample.Offset = offset;
                sample.WorldPosition = target;
            }

            var surface = layout.transform.Find("Environment/Table")?.GetComponent<Renderer>();
            dicePresentation.Apply(dice, timeline.LastRoll, now, surface != null ? surface.sharedMaterial : null);
            UpdateLabels(layout, combat, dice);
            return AppliedFrame != null;
        }

        private void Collect(IReadOnlyList<PresentationEnergyCard> cards,
            Dictionary<PresentationCardIdentity, Sample> next, ResolutionCapture result, double now, Vector3 up)
        {
            foreach (var card in cards)
            {
                if (!board.TryGetView(card.Identity, out var view)) continue;
                var binding = view.CurrentBinding;
                var position = view.transform.position;
                samples.TryGetValue(card.Identity, out var old);
                bool sameView = old != null && ReferenceEquals(old.View, view) &&
                    ReferenceEquals(old.Binding, binding) && old.Card.OwnerId == card.OwnerId;
                if (sameView && old.Card.Zone == card.Zone)
                {
                    old.WorldPosition = position;
                    old.Card = card;
                    next.Add(card.Identity, old);
                    continue;
                }
                var sample = new Sample { View = view, Binding = binding, Card = card, WorldPosition = position };
                // An old public identity in the opposite observed zone is
                // exact proof of a public-to-public transfer. Unknown origin
                // enters by settling in place, never flying out of a private hand.
                bool transfer = sameView && old.Card.Zone != card.Zone;
                if (result != ResolutionCapture.Baseline && (transfer || card.Zone == PresentationZone.Energy))
                {
                    sample.Moving = true;
                    sample.Transfer = transfer;
                    sample.Started = now;
                    sample.Start = transfer ? old.WorldPosition + old.Offset : position + up * 0.22f;
                }
                next.Add(card.Identity, sample);
            }
        }

        private void UpdateLabels(TabletopLayout layout, Transform combat, Transform dice)
        {
            if (cueLabel != null && cueLabel.transform.parent != combat) { RetireLabel(cueLabel); cueLabel = null; }
            if (diceLabel != null && diceLabel.transform.parent != dice) { RetireLabel(diceLabel); diceLabel = null; }
            if (cueLabel == null) cueLabel = CreateLabel("Public resolution cues", combat, new Vector3(-4.55f, 0.18f, 0));
            if (diceLabel == null) diceLabel = CreateLabel("Committed dice", dice, new Vector3(0, 0.82f, 0));
            var lines = new List<string>();
            var recent = timeline.Recent;
            for (int i = Math.Max(0, recent.Count - 3); i < recent.Count; i++)
                lines.Add(PhysicalResolutionTimeline.Describe(recent[i]));
            cueLabel.text = string.Join("\n", lines);
            var roll = timeline.LastRoll;
            diceLabel.text = roll == null || dicePresentation.VisibleCount == 0 ? "" : "LAST ROLL: " +
                (roll.FirstDie?.ToString() ?? "-") + (roll.SecondDie.HasValue ? "   " + roll.SecondDie.Value : "");
            var camera = layout.PresentationCamera;
            if (camera != null)
            {
                cueLabel.transform.rotation = camera.transform.rotation;
                diceLabel.transform.rotation = camera.transform.rotation;
            }
            cueLabel.gameObject.SetActive(cueLabel.text.Length > 0);
            diceLabel.gameObject.SetActive(diceLabel.text.Length > 0);
        }

        private static TextMesh CreateLabel(string name, Transform parent, Vector3 position)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = position;
            root.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var label = root.AddComponent<TextMesh>();
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 48;
            label.characterSize = 0.065f;
            label.color = Color.white;
            label.text = "";
            return label;
        }

        private static void Restore(Sample sample)
        {
            if (sample.View != null) sample.View.TryClearPublicMotion(sample.Binding);
        }

        private void ClearSamples()
        {
            foreach (var sample in samples.Values) Restore(sample);
            samples.Clear();
        }

        public void ClearOwnedVisuals()
        {
            applied = null;
            timeline.Clear();
            ClearSamples();
            dicePresentation.Clear();
            RetireLabel(cueLabel);
            RetireLabel(diceLabel);
            cueLabel = null;
            diceLabel = null;
        }

        private static void RetireLabel(TextMesh label)
        {
            if (label == null) return;
            label.text = "";
            label.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(label.gameObject);
            else DestroyImmediate(label.gameObject);
        }
    }
}
