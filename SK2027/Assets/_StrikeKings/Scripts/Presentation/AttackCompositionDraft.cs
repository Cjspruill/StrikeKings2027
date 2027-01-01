using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;

namespace StrikeKings.Presentation
{
    // Private, decision-scoped preview. The view/controller owns lifetime;
    // this object cannot move gameplay cards, spend energy or send commands.
    public sealed class AttackCompositionDraft
    {
        private readonly AttackCompositionCatalog catalog;
        private int[] chronology = Array.Empty<int>();
        public IReadOnlyList<int> SelectionChronology => Array.AsReadOnly(chronology);
        public AttackCompositionCandidate Current { get; private set; }
        private IReadOnlyList<int> displayOrder = Array.Empty<int>();
        private IReadOnlyList<int> nextCardIds;
        public IReadOnlyList<int> DisplayOrder => displayOrder;
        public IReadOnlyList<int> NextCardIds => nextCardIds ?? (nextCardIds = catalog.NextCardIds(chronology));

        internal bool CanSetChronology(IReadOnlyList<int> ids)
            => ids != null && (ids.Count == 0 || catalog.Resolve(ids) != null);

        internal bool TrySetChronology(IReadOnlyList<int> ids)
            => ids != null && TryReplace(ids.ToArray());
        public int PlacedEnergy => catalog.AvailableEnergy;
        public long ReservedEnergy => Current?.RequiredEnergy ?? 0;
        public int RunningEnergy => PlacedEnergy - (int)ReservedEnergy;
        public bool CanConfirm => Current != null;

        public AttackCompositionDraft(AttackCompositionCatalog catalog)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        }

        private bool TryReplace(int[] next)
        {
            var resolved = next.Length == 0 ? null : catalog.Resolve(next);
            if (next.Length != 0 && resolved == null) return false;
            chronology = next;
            Current = resolved;
            displayOrder = resolved == null ? Array.Empty<int>() :
                (IReadOnlyList<int>)Array.AsReadOnly(resolved.Selections.Select(s => s.CardInstanceId).ToArray());
            nextCardIds = null;
            return true;
        }

        public bool TryAdd(int id)
        {
            if (!NextCardIds.Contains(id)) return false;
            return TryReplace(chronology.Concat(new[] { id }).ToArray());
        }

        public bool TryRemove(int id)
        {
            if (!chronology.Contains(id)) return false;
            return TryReplace(chronology.Where(item => item != id).ToArray());
        }

        public bool TryUndo() => chronology.Length != 0 && TryRemove(chronology[chronology.Length-1]);

        public void Clear()
        {
            chronology = Array.Empty<int>();
            Current = null;
            displayOrder = Array.Empty<int>();
            nextCardIds = null;
        }
    }
}
