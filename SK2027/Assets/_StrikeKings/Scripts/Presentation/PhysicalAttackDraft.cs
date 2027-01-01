using System;
using System.Collections.Generic;
using System.Linq;

namespace StrikeKings.Presentation
{
    // Immutable view-only identity of one host-offered chain. Distinct action
    // indices with identical card order are retained (e.g. tier choices).
    public sealed class PhysicalAttackCandidate
    {
        public int ActionIndex { get; }
        public IReadOnlyList<int> CardIds { get; }

        public PhysicalAttackCandidate(int actionIndex, IEnumerable<int> cardIds)
        {
            if (actionIndex < 0) throw new ArgumentOutOfRangeException(nameof(actionIndex));
            var ids = (cardIds ?? throw new ArgumentNullException(nameof(cardIds))).ToArray();
            if (ids.Length == 0 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length)
                throw new ArgumentException("Expected distinct, positive card identities.", nameof(cardIds));
            ActionIndex = actionIndex;
            CardIds = Array.AsReadOnly(ids);
        }
    }

    // No gameplay commands or rules. Only ordered prefix matching against
    // supplied candidates; these draft values never authorize a host action.
    public sealed class PhysicalAttackDraft
    {
        private readonly PhysicalAttackCandidate[] candidates;
        private int[] order = Array.Empty<int>();
        public PhysicalAttackDraft(IEnumerable<PhysicalAttackCandidate> offered)
        {
            candidates = (offered ?? throw new ArgumentNullException(nameof(offered))).ToArray();
            if (candidates.Any(c => c == null) ||
                candidates.Select(c => c.ActionIndex).Distinct().Count() != candidates.Length)
                throw new ArgumentException("Expected distinct offered indices.", nameof(offered));
        }

        public IReadOnlyList<int> Order => Array.AsReadOnly(order);
        public IReadOnlyList<int> MatchingIndices => Array.AsReadOnly(candidates
            .Where(c => Prefix(c.CardIds, order)).Select(c => c.ActionIndex).ToArray());
        public IReadOnlyList<int> CompleteIndices => Array.AsReadOnly(candidates
            .Where(c => c.CardIds.SequenceEqual(order)).Select(c => c.ActionIndex).ToArray());
        public IReadOnlyList<int> NextCardIds => Array.AsReadOnly(candidates
            .Where(c => c.CardIds.Count > order.Length && Prefix(c.CardIds, order))
            .Select(c => c.CardIds[order.Length]).Distinct().ToArray());

        private static bool Prefix(IReadOnlyList<int> candidate, IReadOnlyList<int> prefix)
        {
            if (candidate.Count < prefix.Count) return false;
            for (int i = 0; i < prefix.Count; i++)
                if (candidate[i] != prefix[i]) return false;
            return true;
        }

        public bool CanSetOrder(IEnumerable<int> ids)
        {
            if (ids == null) return false;
            var next = ids.ToArray();
            return next.Length == 0 || candidates.Any(c => Prefix(c.CardIds, next));
        }

        public bool TrySetOrder(IEnumerable<int> ids)
        {
            if (ids == null) return false;
            var next = ids.ToArray();
            if (!CanSetOrder(next)) return false;
            order = next;
            return true;
        }
    }
}
