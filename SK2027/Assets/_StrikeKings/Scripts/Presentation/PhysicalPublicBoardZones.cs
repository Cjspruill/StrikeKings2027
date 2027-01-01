using System;
using System.Collections.Generic;
using UnityEngine;

namespace StrikeKings.Presentation
{
    // Owned exclusively by PhysicalEnergyBoardView. No input, no card instance
    // IDs for anonymous zones, no separate frame consumer or host references.
    internal sealed class PhysicalPublicBoardZones
    {
        // Greybox draw/discard piles use bounded visual thickness. Count labels
        // remain exact; this is not a restriction on actual deck or discard size.
        internal const int MaximumAnonymousPileViews = 6;

        private sealed class Entry
        {
            internal PhysicalCardView View;
            internal PhysicalCardBinding Binding;
        }

        private readonly Dictionary<TabletopAnchorRole, List<Entry>> groups =
            new Dictionary<TabletopAnchorRole, List<Entry>>();
        private readonly Dictionary<TabletopAnchorRole, TextMesh> labels =
            new Dictionary<TabletopAnchorRole, TextMesh>();

        internal int VisualCount
        {
            get
            {
                int count = 0;
                foreach (var group in groups.Values) count += group.Count;
                return count;
            }
        }

        internal bool Owns(PhysicalCardView view)
        {
            foreach (var group in groups.Values)
                foreach (var entry in group)
                    if (entry.View == view) return true;
            return false;
        }

        internal static int AnonymousDiscardCount(PresentationBoardParticipant participant)
            => Mathf.Clamp(participant.PublicState.DiscardCount -
                participant.ObservedDiscardEnergyCards.Count, 0, MaximumAnonymousPileViews);

        internal bool TryGetCard(TabletopAnchorRole role, int index, out PhysicalCardView card)
        {
            card = null;
            if (!groups.TryGetValue(role, out var group) || index < 0 || index >= group.Count)
                return false;
            var entry = group[index];
            if (entry.View == null || !entry.View.IsCurrent(entry.Binding)) return false;
            card = entry.View;
            return true;
        }

        internal bool Apply(PresentationFrame frame, TabletopLayout layout, PhysicalCardView prefab,
            Transform owner, Func<PresentationLifetimeToken, bool> guard,
            TabletopAnchorRole? suppressedHand = null)
        {
            return ApplySeat(frame, frame.Board.PlayerOne, false, layout, prefab, owner, guard, suppressedHand) &&
                ApplySeat(frame, frame.Board.PlayerTwo, true, layout, prefab, owner, guard, suppressedHand);
        }

        private bool ApplySeat(PresentationFrame frame, PresentationBoardParticipant seat, bool second,
            TabletopLayout layout, PhysicalCardView prefab, Transform owner,
            Func<PresentationLifetimeToken, bool> guard, TabletopAnchorRole? suppressedHand)
        {
            var state = seat.PublicState;
            var hand = second ? TabletopAnchorRole.SeatTwoHand : TabletopAnchorRole.SeatOneHand;
            var fighter = second ? TabletopAnchorRole.SeatTwoFighter : TabletopAnchorRole.SeatOneFighter;
            var deck = second ? TabletopAnchorRole.SeatTwoDeck : TabletopAnchorRole.SeatOneDeck;
            var discard = second ? TabletopAnchorRole.SeatTwoDiscard : TabletopAnchorRole.SeatOneDiscard;
            var energy = second ? TabletopAnchorRole.SeatTwoEnergy : TabletopAnchorRole.SeatOneEnergy;

            if (state.HandCount < 0 || state.DeckCount < 0 ||
                state.DiscardCount < seat.ObservedDiscardEnergyCards.Count ||
                string.IsNullOrWhiteSpace(state.FighterId) || string.IsNullOrWhiteSpace(state.FighterName))
                return false;

            int anonymousDiscard = AnonymousDiscardCount(seat);
            return ApplyGroup(frame, layout, prefab, owner, guard, fighter, 1, 1,
                    state.FighterId, state.FighterName) &&
                ApplyGroup(frame, layout, prefab, owner, guard, hand,
                    suppressedHand == hand ? 0 : state.HandCount, state.HandCount) &&
                ApplyGroup(frame, layout, prefab, owner, guard, deck,
                    Mathf.Min(state.DeckCount, MaximumAnonymousPileViews),
                    Mathf.Min(state.DeckCount, MaximumAnonymousPileViews)) &&
                ApplyGroup(frame, layout, prefab, owner, guard, discard, anonymousDiscard,
                    anonymousDiscard + seat.ObservedDiscardEnergyCards.Count) &&
                ApplyLabel(layout, hand, "Hand", state.HandCount) &&
                ApplyLabel(layout, deck, "Deck", state.DeckCount) &&
                ApplyLabel(layout, discard, "Discard", state.DiscardCount) &&
                ApplyLabel(layout, energy, "Energy", seat.AvailableEnergy);
        }

        private bool ApplyGroup(PresentationFrame frame, TabletopLayout layout,
            PhysicalCardView prefab, Transform owner, Func<PresentationLifetimeToken, bool> guard,
            TabletopAnchorRole role, int count, int stackCount, string catalogId = null, string title = null)
        {
            if (!layout.TryGetAnchor(role, out _)) return false;
            if (!groups.TryGetValue(role, out var group))
            {
                group = new List<Entry>();
                groups.Add(role, group);
            }
            while (group.Count > count)
            {
                Retire(group[group.Count - 1]);
                group.RemoveAt(group.Count - 1);
            }

            for (int i = 0; i < count; i++)
            {
                Entry entry = i < group.Count ? group[i] : null;
                bool catalog = catalogId != null;
                if (entry == null || entry.View == null || !entry.View.IsCurrent(entry.Binding) ||
                    (catalog ? entry.View.Face != PhysicalCardFace.CatalogFace ||
                        entry.View.CatalogId(entry.Binding) != catalogId ||
                        entry.View.DisplayName(entry.Binding) != title
                        : entry.View.Face != PhysicalCardFace.Concealed))
                {
                    if (entry != null) Retire(entry);
                    var instance = UnityEngine.Object.Instantiate(prefab, owner);
                    instance.gameObject.name = catalog ? "Public Fighter Card" : "Anonymous Card Back";
                    instance.gameObject.SetActive(true);
                    var binding = catalog
                        ? instance.TryBindCatalogFace(frame.Generation, catalogId, title, guard)
                        : instance.TryBindConcealed(frame.Generation, guard);
                    entry = new Entry { View = instance, Binding = binding };
                    if (i < group.Count) group[i] = entry;
                    else group.Add(entry);
                    if (binding == null) return false;
                }

                bool placed;
                if (catalog) placed = entry.View.TryPlaceAtAnchor(entry.Binding, layout, role);
                else if (role == TabletopAnchorRole.SeatOneHand || role == TabletopAnchorRole.SeatTwoHand)
                    placed = entry.View.TryPlaceInRow(entry.Binding, layout, role, i, count);
                else placed = entry.View.TryPlaceInPile(entry.Binding, layout, role, i, stackCount);
                if (!placed) return false;
            }
            return true;
        }

        private bool ApplyLabel(TabletopLayout layout, TabletopAnchorRole role, string name, int count)
        {
            if (!layout.TryGetAnchor(role, out var anchor)) return false;
            if (!labels.TryGetValue(role, out var label) || label == null)
            {
                var obj = new GameObject("Public Count Label");
                label = obj.AddComponent<TextMesh>();
                label.anchor = TextAnchor.MiddleCenter;
                label.alignment = TextAlignment.Center;
                label.fontSize = 48;
                label.characterSize = 0.035f;
                label.richText = false;
                label.color = Color.white;
                labels[role] = label;
            }
            // Near edge of each seat-relative footprint, separate from the card
            // faces. The opposing seat's anchor rotates this with the seat.
            label.transform.SetParent(anchor, false);
            float z = role == TabletopAnchorRole.SeatOneHand || role == TabletopAnchorRole.SeatTwoHand
                ? -0.67f : -0.69f;
            label.transform.localPosition = new Vector3(0, 0.025f, z);
            label.transform.localRotation = Quaternion.Euler(90, 0, 0);
            label.transform.localScale = Vector3.one;
            label.text = name + " " + count;
            return true;
        }

        internal void Clear()
        {
            foreach (var group in groups.Values)
                foreach (var entry in group) Retire(entry);
            groups.Clear();
            foreach (var label in labels.Values)
                if (label != null)
                {
                    label.text = string.Empty;
                    DestroyVisual(label.gameObject);
                }
            labels.Clear();
        }

        private static void Retire(Entry entry)
        {
            if (entry == null || entry.View == null) return;
            entry.View.Clear();
            DestroyVisual(entry.View.gameObject);
        }

        private static void DestroyVisual(GameObject obj)
        {
            obj.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
