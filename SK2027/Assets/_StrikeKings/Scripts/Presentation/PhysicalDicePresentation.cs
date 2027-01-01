using System;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using Object = UnityEngine.Object;

namespace StrikeKings.Presentation
{
    // Visual-only d6 display. It consumes a sanitized committed outcome, not an
    // attack request, random source, physics simulation, or pending command.
    public sealed class PhysicalDicePresentation
    {
        public const float DieSize = 0.48f;
        public const double SettleSeconds = 0.24;
        private const float Spacing = 0.64f;
        private Transform anchor;
        private Transform root;
        private readonly Transform[] dice = new Transform[2];
        private ReleaseSceneEventSignal outcome;
        private double started;

        public int VisibleCount => outcome != null && root != null && root.gameObject.activeSelf
            ? (outcome.SecondDie.HasValue ? 2 : 1) : 0;
        public long? AppliedSequence => VisibleCount > 0 ? outcome.SequenceNumber : (long?)null;

        public bool TryGetDie(int index, out Transform die, out int value)
        {
            die = null;
            value = 0;
            if (index < 0 || index >= VisibleCount || dice[index] == null) return false;
            die = dice[index];
            value = index == 0 ? outcome.FirstDie.Value : outcome.SecondDie.Value;
            return true;
        }

        // Both standard d6 opposite faces sum to seven.
        public static Vector3 FaceNormal(int value)
        {
            switch (value)
            {
                case 1: return Vector3.up;
                case 2: return Vector3.forward;
                case 3: return Vector3.right;
                case 4: return Vector3.left;
                case 5: return Vector3.back;
                case 6: return Vector3.down;
                default: return Vector3.zero;
            }
        }

        private static bool IsDie(int? value) => value.HasValue && value.Value >= 1 && value.Value <= 6;

        private static bool Valid(ReleaseSceneEventSignal signal)
        {
            if (signal == null || signal.SequenceNumber <= 0 || !IsDie(signal.FirstDie)) return false;
            switch (signal.PublicEventType)
            {
                case GameplayEventType.AttackLanded:
                case GameplayEventType.AttackMissed:
                    return !signal.SecondDie.HasValue;
                case GameplayEventType.NowOrNeverSucceeded:
                case GameplayEventType.NowOrNeverFailed:
                    return IsDie(signal.SecondDie);
                default:
                    return false;
            }
        }

        public bool Apply(Transform targetAnchor, ReleaseSceneEventSignal signal,
            double now, Material sourceMaterial = null)
        {
            if (targetAnchor == null || !Valid(signal) || double.IsNaN(now) || double.IsInfinity(now))
            {
                Hide();
                return false;
            }

            if (root == null || anchor != targetAnchor || root.parent != targetAnchor)
            {
                Clear();
                anchor = targetAnchor;
                root = Child(anchor, "Physical Dice Outcome");
                root.gameObject.SetActive(false);
            }

            bool changed = outcome == null || outcome.MatchId != signal.MatchId ||
                outcome.SequenceNumber != signal.SequenceNumber;
            outcome = signal;
            if (changed) started = now;

            int count = signal.SecondDie.HasValue ? 2 : 1;
            for (int i = 0; i < count; i++)
            {
                if (dice[i] == null) dice[i] = CreateDie(root, i, sourceMaterial);
                var value = i == 0 ? signal.FirstDie.Value : signal.SecondDie.Value;
                float t = Mathf.Clamp01((float)((now - started) / SettleSeconds));
                float remain = (1f - t) * (1f - t);
                float x = count == 1 ? 0f : (i == 0 ? -Spacing * 0.5f : Spacing * 0.5f);
                float yaw = (i == 0 ? 12f : -12f) + (i == 0 ? 40f : -40f) * remain;

                // The die's known face stays UP throughout the cosmetic settle.
                // No false intermediary rolls and no simulation using UnityEngine.Random.
                dice[i].localPosition = new Vector3(x, DieSize * 0.5f + 0.012f + 0.20f * remain, 0f);
                dice[i].localRotation = Quaternion.AngleAxis(yaw, Vector3.up) *
                    Quaternion.FromToRotation(FaceNormal(value), Vector3.up);
                dice[i].gameObject.SetActive(true);
            }
            if (count == 1 && dice[1] != null) dice[1].gameObject.SetActive(false);
            root.gameObject.SetActive(true);
            return true;
        }

        // Hide a canceled/forced/no-roll outcome synchronously; cached objects
        // stay inactive for reuse during this same match.
        private void Hide()
        {
            outcome = null;
            started = 0;
            if (root != null) root.gameObject.SetActive(false);
        }

        // Full generation/owner cleanup; no stale transforms or event refs.
        public void Clear()
        {
            Hide();
            if (root != null)
            {
                if (Application.isPlaying) Object.Destroy(root.gameObject);
                else Object.DestroyImmediate(root.gameObject);
            }
            root = null;
            anchor = null;
            dice[0] = null;
            dice[1] = null;
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static Transform CreateDie(Transform parent, int index, Material sourceMaterial)
        {
            var die = Child(parent, "Die " + (index + 1));
            var body = Primitive(die, PrimitiveType.Cube, "Body", Vector3.zero,
                Vector3.one * DieSize, Quaternion.identity, sourceMaterial,
                new Color(0.92f, 0.93f, 0.95f));
            // Reuse the same shared material for the pips; per-renderer blocks
            // override color without instantiating any materials.
            var material = body.sharedMaterial;

            for (int value = 1; value <= 6; value++)
            {
                Vector3 normal = FaceNormal(value);
                Vector3 u = Vector3.Cross(normal,
                    Mathf.Abs(normal.y) > 0.5f ? Vector3.forward : Vector3.up).normalized;
                Vector3 v = Vector3.Cross(normal, u);
                var face = Child(die, "Face " + value);
                face.localPosition = normal * (DieSize * 0.5f + 0.0015f);
                var rotation = Quaternion.FromToRotation(Vector3.up, normal);
                for (int row = -1; row <= 1; row++)
                    for (int col = -1; col <= 1; col++)
                    {
                        if (!HasPip(value, col, row)) continue;
                        Primitive(face, PrimitiveType.Sphere, "Pip",
                            (col * u + row * v) * (DieSize * 0.25f),
                            new Vector3(0.072f, 0.009f, 0.072f), rotation, material,
                            new Color(0.055f, 0.065f, 0.085f));
                    }
            }
            return die;
        }

        private static bool HasPip(int value, int col, int row)
        {
            bool center = col == 0 && row == 0;
            bool corner = col != 0 && row != 0;
            bool diagonal = corner && col == row;
            switch (value)
            {
                case 1: return center;
                case 2: return diagonal;
                case 3: return diagonal || center;
                case 4: return corner;
                case 5: return corner || center;
                case 6: return col != 0;
                default: return false;
            }
        }

        private static Renderer Primitive(Transform parent, PrimitiveType type, string name,
            Vector3 position, Vector3 scale, Quaternion rotation, Material shared, Color color)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            obj.transform.localRotation = rotation;
            var collider = obj.GetComponent<Collider>();
            if (collider != null)
            {
                // Disable immediately, even when Destroy is delayed in play.
                collider.enabled = false;
                if (Application.isPlaying) Object.Destroy(collider);
                else Object.DestroyImmediate(collider);
            }
            var renderer = obj.GetComponent<Renderer>();
            if (shared != null) renderer.sharedMaterial = shared;
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", color);
            properties.SetColor("_Color", color);
            renderer.SetPropertyBlock(properties);
            return renderer;
        }
    }
}
