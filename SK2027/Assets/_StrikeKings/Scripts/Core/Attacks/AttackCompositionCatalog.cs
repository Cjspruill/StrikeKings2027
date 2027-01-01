using System;
using System.Collections.Generic;
using System.Linq;

namespace StrikeKings.Core
{
    // One exact, already authority-approved offer. Energy is a guaranteed
    // projection, not a payment or permission to submit a historical command.
    public sealed class AttackCompositionCandidate
    {
        public int ActionIndex { get; }
        public IReadOnlyList<AttackSelection> Selections { get; }
        public long RequiredEnergy { get; }

        public AttackCompositionCandidate(int actionIndex,
            IEnumerable<AttackSelection> selections, long requiredEnergy)
        {
            if (actionIndex < 0) throw new ArgumentOutOfRangeException(nameof(actionIndex));
            if (requiredEnergy < 0) throw new ArgumentOutOfRangeException(nameof(requiredEnergy));
            var copy = (selections ?? throw new ArgumentNullException(nameof(selections))).ToArray();
            if (copy.Length == 0 || copy.Length > AttackSequenceSelection.MaximumCardCount ||
                copy.Any(s => s == null || s.CardInstanceId <= 0 ||
                    (s.AssignedTier != AttackTier.Tier1 && s.AssignedTier != AttackTier.Tier2 &&
                     s.AssignedTier != AttackTier.Tier3)) ||
                copy.Select(s => s.CardInstanceId).Distinct().Count() != copy.Length)
                throw new ArgumentException("Expected one to three distinct, valid attack selections.", nameof(selections));
            for (int i = 0; i < copy.Length; i++)
            {
                if (i > 0 && !AttackSequenceSelection.CanFollowTier(copy[i-1].AssignedTier, copy[i].AssignedTier))
                    throw new ArgumentException("Attack selections must ascend.", nameof(selections));
                if (copy[i].RequestsTierSubstitution && (i == 0 || i != copy.Length - 1))
                    throw new ArgumentException("Substitution is only allowed on a final link.", nameof(selections));
            }
            ActionIndex = actionIndex;
            Selections = Array.AsReadOnly(copy);
            RequiredEnergy = requiredEnergy;
        }
    }

    // Detached catalogue indexed once per authorized decision. It ranks only
    // supplied exact offers and never invents eligibility, costs or commands.
    public sealed class AttackCompositionCatalog
    {
        private readonly Dictionary<(int, int, int), List<AttackCompositionCandidate>> groups =
            new Dictionary<(int, int, int), List<AttackCompositionCandidate>>();
        private readonly int[] cardIds;
        private int[] reachableIndices;
        private IReadOnlyList<int> reachableView;
        public int AvailableEnergy { get; }

        public AttackCompositionCatalog(int availableEnergy,
            IEnumerable<AttackCompositionCandidate> candidates)
        {
            if (availableEnergy < 0) throw new ArgumentOutOfRangeException(nameof(availableEnergy));
            AvailableEnergy = availableEnergy;
            var indices = new HashSet<int>();
            var ids = new SortedSet<int>();
            foreach (var candidate in candidates ?? throw new ArgumentNullException(nameof(candidates)))
            {
                if (candidate == null || !indices.Add(candidate.ActionIndex))
                    throw new ArgumentException("Expected distinct non-null offers.", nameof(candidates));
                if (candidate.RequiredEnergy > availableEnergy) continue;
                var selected = candidate.Selections.Select(s => s.CardInstanceId).ToArray();
                var key = Key(selected);
                if (!groups.TryGetValue(key, out var group))
                    groups.Add(key, group = new List<AttackCompositionCandidate>());
                group.Add(candidate);
                foreach (int id in selected) ids.Add(id);
            }
            cardIds = ids.ToArray();
        }

        // Build once from the frozen, authorized decision. This is shared
        // with the upcoming AI adapter; no live Match or hidden zones read.
        internal static AttackCompositionCatalog FromDecision(PlayerDecisionSnapshot decision)
        {
            if (decision == null || !decision.PrivateCardsVisible ||
                decision.Reaction != null || decision.Context.Phase != MatchPhase.Attack ||
                decision.PlayerId != decision.TurnOwnerId)
                return null;

            var hand = decision.OwnHand.ToDictionary(c => c.InstanceId);
            var profile = AIAttackModifierProfile.From(decision);
            int fighter = profile.Titan ? 1 : 0;
            int effect = profile.Special == SpecialType.Flow ? -1 : 0;
            var commands = decision.LegalActions.Commands;
            var candidates = new List<AttackCompositionCandidate>();
            for (int index = 0; index < commands.Count; index++)
            {
                var command = commands[index];
                if (command == null || command.Type != GameCommandType.DeclareAttackSequence ||
                    command.PlayerId != decision.PlayerId || command.Context != decision.Context ||
                    command.AttackSequence == null) continue;

                var selections = command.AttackSequence.Selections;
                var costs = new List<int>(selections.Count);
                foreach (var selection in selections)
                {
                    if (!hand.TryGetValue(selection.CardInstanceId, out var card) ||
                        card.OwnerId != decision.PlayerId || card.Zone != CardZone.Hand ||
                        card.CardType != CardType.Attack || !card.PrintedEnergyCost.HasValue ||
                        card.PrintedEnergyCost.Value < 0)
                        break;
                    costs.Add(card.PrintedEnergyCost.Value);
                }
                if (costs.Count != selections.Count) continue;
                var projection = AttackSequenceEnergyEvaluator.Evaluate(costs,
                    decision.Self.AvailableEnergy, fighter, effect);
                if (projection.CanAfford)
                    candidates.Add(new AttackCompositionCandidate(index, selections, projection.RequiredEnergy));
            }
            return new AttackCompositionCatalog(decision.Self.AvailableEnergy, candidates);
        }

        private static (int, int, int) Key(IReadOnlyList<int> selected)
        {
            var sorted = selected.OrderBy(id => id).ToArray();
            return (sorted[0], sorted.Length > 1 ? sorted[1] : 0, sorted.Length > 2 ? sorted[2] : 0);
        }

        private static bool Valid(IReadOnlyList<int> selected) =>
            selected != null && selected.Count > 0 &&
            selected.Count <= AttackSequenceSelection.MaximumCardCount &&
            selected.All(id => id > 0) && selected.Distinct().Count() == selected.Count;

        public AttackCompositionCandidate Resolve(IReadOnlyList<int> chronology)
        {
            if (!Valid(chronology) || !groups.TryGetValue(Key(chronology), out var group))
                return null;

            var positions = new Dictionary<int, int>();
            for (int i = 0; i < chronology.Count; i++) positions.Add(chronology[i], i);
            AttackCompositionCandidate best = null;
            foreach (var candidate in group)
            {
                // Equal assigned tiers must retain the original click order.
                bool stable = true;
                for (int i = 1; i < candidate.Selections.Count; i++)
                {
                    var left = candidate.Selections[i-1];
                    var right = candidate.Selections[i];
                    if (left.AssignedTier == right.AssignedTier &&
                        positions[left.CardInstanceId] > positions[right.CardInstanceId])
                    {
                        stable = false;
                        break;
                    }
                }
                if (stable && (best == null || Compare(candidate, best, positions) < 0))
                    best = candidate;
            }
            return best;
        }

        private static int Inversions(AttackCompositionCandidate c, Dictionary<int, int> positions)
        {
            int count = 0;
            for (int i = 0; i < c.Selections.Count; i++)
                for (int j = i + 1; j < c.Selections.Count; j++)
                    if (positions[c.Selections[i].CardInstanceId] > positions[c.Selections[j].CardInstanceId])
                        count++;
            return count;
        }

        private static int Compare(AttackCompositionCandidate a, AttackCompositionCandidate b,
            Dictionary<int, int> positions)
        {
            int result = b.Selections.Select(s => s.AssignedTier).Distinct().Count()
                .CompareTo(a.Selections.Select(s => s.AssignedTier).Distinct().Count());
            if (result != 0) return result;
            result = Inversions(a, positions).CompareTo(Inversions(b, positions));
            if (result != 0) return result;
            result = a.Selections.Count(s => s.RequestsTierSubstitution)
                .CompareTo(b.Selections.Count(s => s.RequestsTierSubstitution));
            if (result != 0) return result;
            for (int i = 0; i < a.Selections.Count; i++)
            {
                result = ((int)a.Selections[i].AssignedTier).CompareTo((int)b.Selections[i].AssignedTier);
                if (result != 0) return result;
            }
            for (int i = 0; i < a.Selections.Count; i++)
            {
                result = a.Selections[i].CardInstanceId.CompareTo(b.Selections[i].CardInstanceId);
                if (result != 0) return result;
            }
            // Semantically identical duplicate offers have a stable fallback.
            return a.ActionIndex.CompareTo(b.ActionIndex);
        }

        // A card can be appended to selection chronology even when its
        // actual display position is before an already selected card.
        public IReadOnlyList<int> NextCardIds(IReadOnlyList<int> chronology)
        {
            if (chronology == null || chronology.Count >= AttackSequenceSelection.MaximumCardCount ||
                (chronology.Count != 0 && Resolve(chronology) == null))
                return Array.Empty<int>();
            var result = new List<int>();
            foreach (int id in cardIds)
            {
                if (chronology.Contains(id)) continue;
                if (Resolve(chronology.Concat(new[] { id }).ToArray()) != null)
                    result.Add(id);
            }
            return result.AsReadOnly();
        }

        // AI can score precisely the exact offers reachable by choosing
        // cards in some valid selection chronology, not arbitrary variants.
        public IReadOnlyList<int> ReachableActionIndices()
        {
            EnsureReachability();
            return reachableView;
        }

        public bool IsReachableActionIndex(int actionIndex)
        {
            EnsureReachability();
            return Array.BinarySearch(reachableIndices, actionIndex) >= 0;
        }

        // Cache once per immutable catalogue. Neither action ranking nor
        // repeated input confirmation needs to enumerate chronologies again.
        private void EnsureReachability()
        {
            if (reachableView != null) return;
            var reachable = new SortedSet<int>();
            void Visit(int[] chronology)
            {
                foreach (int id in NextCardIds(chronology))
                {
                    var next = chronology.Concat(new[] { id }).ToArray();
                    var candidate = Resolve(next);
                    if (candidate == null) continue;
                    reachable.Add(candidate.ActionIndex);
                    Visit(next);
                }
            }
            Visit(Array.Empty<int>());
            reachableIndices = reachable.ToArray();
            reachableView = Array.AsReadOnly(reachableIndices);
        }
    }
}
