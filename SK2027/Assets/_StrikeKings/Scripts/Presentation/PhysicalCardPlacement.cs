using UnityEngine;

namespace StrikeKings.Presentation
{
    // Layout only. A row's capacity is not a restriction on legal card counts.
    public static class PhysicalCardPlacement
    {
        public const float CardThickness = 0.03f;
        public const float PreferredGap = 0.08f;

        public static bool TryGetRowOffset(TabletopAnchorRole role, int index, int count,
            out Vector3 offset)
        {
            offset = default;
            if (count <= 0 || index < 0 || index >= count) return false;
            switch (role)
            {
                case TabletopAnchorRole.SeatOneHand:
                case TabletopAnchorRole.SeatTwoHand:
                case TabletopAnchorRole.SeatOneEnergy:
                case TabletopAnchorRole.SeatTwoEnergy:
                case TabletopAnchorRole.Combat:
                    break;
                default:
                    return false;
            }

            foreach (var spec in TabletopLayoutDefinition.Anchors)
            {
                if (spec.Role != role) continue;
                float width = TabletopLayoutDefinition.CardFootprint.x;
                if (spec.Footprint.x < width ||
                    spec.Footprint.y < TabletopLayoutDefinition.CardFootprint.y) return false;
                float step = count == 1 ? 0f : Mathf.Min(width + PreferredGap,
                    (spec.Footprint.x - width) / (count - 1));
                // Overflow uses modest overlap, not truncation. Heights are
                // slightly stepped only when overlapping to avoid coplanar faces.
                float rise = step < width && count > 1 ? 0.05f * index / (count - 1) : 0f;
                offset = new Vector3((index - (count - 1) * 0.5f) * step, rise, 0f);
                return true;
            }
            return false;
        }
    }
}
