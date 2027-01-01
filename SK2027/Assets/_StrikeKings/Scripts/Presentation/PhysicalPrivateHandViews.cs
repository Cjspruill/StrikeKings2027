using System;
using System.Collections.Generic;
using StrikeKings.Infrastructure;
using UnityEngine;

namespace StrikeKings.Presentation
{
    // Owned helper. No host, no commands, and no retained private decision
    // snapshot. Every face is tied to the exact revealed decision binding.
    internal sealed class PhysicalPrivateHandViews
    {
        private sealed class Entry
        {
            internal PhysicalCardView View;
            internal PhysicalCardBinding Binding;
        }

        private readonly Dictionary<PresentationCardIdentity, Entry> cards =
            new Dictionary<PresentationCardIdentity, Entry>();

        internal PresentationDecisionBinding Decision { get; private set; }
        internal TabletopAnchorRole? Role { get; private set; }
        internal int Count => cards.Count;

        internal bool Owns(PhysicalCardView view)
        {
            foreach (var entry in cards.Values)
                if (entry.View == view) return true;
            return false;
        }

        internal bool TryGet(PresentationCardIdentity identity, out PhysicalCardView view)
        {
            view = null;
            if (!cards.TryGetValue(identity, out var entry) || entry.View == null ||
                !entry.View.IsCurrent(entry.Binding)) return false;
            view = entry.View;
            return true;
        }

        internal bool Apply(PresentationFrame frame, PresentationDecisionBinding expected,
            IReadOnlyList<ReleaseSceneCardView> hand, TabletopAnchorRole role,
            TabletopLayout layout, PhysicalCardView prefab, Transform owner,
            Func<PresentationLifetimeToken, bool> guard)
        {
            if (!ReferenceEquals(Decision, expected) || Role != role) Clear();
            Decision = expected;
            Role = role;
            var desired = new HashSet<PresentationCardIdentity>();
            for (int i = 0; i < hand.Count; i++)
            {
                var source = hand[i];
                if (source == null || source.InstanceId <= 0 || string.IsNullOrWhiteSpace(source.DisplayName))
                    return false;
                var identity = new PresentationCardIdentity(frame.Board.MatchId, source.InstanceId);
                if (!desired.Add(identity)) return false;
                if (!cards.TryGetValue(identity, out var entry) || entry.View == null ||
                    !entry.View.IsCurrent(entry.Binding) ||
                    entry.View.DisplayName(entry.Binding) != source.DisplayName)
                {
                    if (entry != null)
                    {
                        Retire(entry);
                        cards.Remove(identity);
                    }
                    var instance = UnityEngine.Object.Instantiate(prefab, owner);
                    // Do not put private names or IDs in scene object names.
                    instance.gameObject.name = "Authorized Hand Card";
                    instance.gameObject.SetActive(true);
                    var binding = instance.TryBindRuntimeFace(frame.Generation, identity, source.DisplayName, guard);
                    entry = new Entry { View = instance, Binding = binding };
                    cards.Add(identity, entry);
                    if (binding == null) return false;
                }
                if (!entry.View.TryPlaceInRow(entry.Binding, layout, role, i, hand.Count)) return false;
            }
            var obsolete = new List<PresentationCardIdentity>();
            foreach (var pair in cards)
                if (!desired.Contains(pair.Key)) obsolete.Add(pair.Key);
            foreach (var identity in obsolete)
            {
                Retire(cards[identity]);
                cards.Remove(identity);
            }
            return true;
        }

        internal void Clear()
        {
            Decision = null;
            Role = null;
            foreach (var entry in cards.Values) Retire(entry);
            cards.Clear();
        }

        private static void Retire(Entry entry)
        {
            if (entry == null || entry.View == null) return;
            // Clear private text and identities immediately, even if Unity
            // destroys the object only at the end of the frame.
            entry.View.Clear();
            entry.View.gameObject.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(entry.View.gameObject);
            else UnityEngine.Object.DestroyImmediate(entry.View.gameObject);
        }
    }
}
