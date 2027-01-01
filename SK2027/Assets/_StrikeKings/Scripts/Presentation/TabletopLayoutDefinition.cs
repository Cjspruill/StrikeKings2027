using System;
using System.Collections.Generic;
using UnityEngine;

namespace StrikeKings.Presentation
{
    // Physical seats are stable, independent of active player or viewing camera.
    public enum TabletopAnchorRole
    {
        SeatOneHand = 1, SeatOneFighter, SeatOneDeck, SeatOneDiscard,
        SeatOneEnergy, SeatOneEffects,
        SeatTwoHand, SeatTwoFighter, SeatTwoDeck, SeatTwoDiscard,
        SeatTwoEnergy, SeatTwoEffects,
        Combat, Dice, Binder
    }

    public enum TabletopCameraPose { Home, Binder, SeatOne, SeatTwo }

    public readonly struct TabletopAnchorSpec
    {
        public TabletopAnchorRole Role { get; }
        public Vector3 Position { get; }
        public Vector2 Footprint { get; }
        public float Yaw { get; }

        internal TabletopAnchorSpec(TabletopAnchorRole role, float x, float z,
            float width, float depth, float yaw = 0f)
        {
            Role = role;
            Position = new Vector3(x, TabletopLayoutDefinition.AnchorHeight, z);
            Footprint = new Vector2(width, depth);
            Yaw = yaw;
        }
    }

    // Provisional greybox dimensions in local table units, not gameplay rules.
    // Immutable value-only geometry; no scene references or session state.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class TabletopLayoutDefinition
    {
        public const float MatWidth = 14f;
        public const float MatDepth = 9.6f;
        public const float AnchorHeight = 0.025f;
        public static readonly Vector2 CardFootprint = new Vector2(0.72f, 1.0f);

        public static IReadOnlyList<TabletopAnchorSpec> Anchors { get; } =
            Array.AsReadOnly(new[]
            {
                new TabletopAnchorSpec(TabletopAnchorRole.SeatOneHand, 0, -3.95f, 6, 1.1f),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatOneFighter, -4.65f, -1.85f, 1.45f, 1.8f),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatOneDeck, 5.8f, -2.6f, 1.05f, 1.35f),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatOneDiscard, 4.35f, -2.6f, 1.05f, 1.35f),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatOneEnergy, 0, -2.05f, 5.6f, 1.3f),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatOneEffects, -4.9f, -3.75f, 2.5f, 0.8f),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatTwoHand, 0, 3.95f, 6, 1.1f, 180),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatTwoFighter, 4.65f, 1.85f, 1.45f, 1.8f, 180),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatTwoDeck, -5.8f, 2.6f, 1.05f, 1.35f, 180),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatTwoDiscard, -4.35f, 2.6f, 1.05f, 1.35f, 180),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatTwoEnergy, 0, 2.05f, 5.6f, 1.3f, 180),
                new TabletopAnchorSpec(TabletopAnchorRole.SeatTwoEffects, 4.9f, 3.75f, 2.5f, 0.8f, 180),
                new TabletopAnchorSpec(TabletopAnchorRole.Combat, 0, 0, 5.2f, 1.4f),
                new TabletopAnchorSpec(TabletopAnchorRole.Dice, 4.6f, 0, 1.65f, 1.25f),
                // Binder is a pre-match overlay on the same physical table,
                // deliberately not a simultaneous gameplay zone.
                new TabletopAnchorSpec(TabletopAnchorRole.Binder, 0, 0, 6.6f, 4.4f)
            });

        public static bool TryGetCameraPose(TabletopCameraPose pose,
            out Vector3 position, out Quaternion rotation, out float size)
        {
            switch (pose)
            {
                case TabletopCameraPose.Home:
                    position = new Vector3(0, 11, -12);
                    size = 7.2f;
                    break;
                case TabletopCameraPose.Binder:
                    position = new Vector3(0, 11, -4);
                    size = 3.9f;
                    break;
                case TabletopCameraPose.SeatOne:
                    position = new Vector3(0, 13, -9);
                    size = 6.6f;
                    break;
                case TabletopCameraPose.SeatTwo:
                    position = new Vector3(0, 13, 9);
                    size = 6.6f;
                    break;
                default:
                    position = default;
                    rotation = Quaternion.identity;
                    size = 0;
                    return false;
            }
            rotation = Quaternion.LookRotation(-position, Vector3.up);
            return true;
        }
    }
}
