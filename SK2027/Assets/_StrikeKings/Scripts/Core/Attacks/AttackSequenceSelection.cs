using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class AttackSequenceSelection
    {
        public const int MaximumCardCount = 3;

        public IReadOnlyList<AttackSelection>
            Selections
        { get; }

        public int Count => Selections.Count;

        // Declaration order, not combat-link qualification. AttackSelection
        // already guarantees each assigned tier is a single valid tier.
        internal static bool CanFollowTier(AttackTier previous, AttackTier next)
        {
            return (int)next >= (int)previous;
        }

        public AttackSequenceSelection(
            IReadOnlyList<AttackSelection> selections)
        {
            if (selections == null)
            {
                throw new ArgumentNullException(
                    nameof(selections));
            }

            if (selections.Count < 1 ||
                selections.Count > MaximumCardCount)
            {
                throw new ArgumentException(
                    "An attack sequence must contain " +
                    "between one and three cards.",
                    nameof(selections));
            }

            var selectedIds = new HashSet<int>();

            var copiedSelections =
                new List<AttackSelection>(
                    selections.Count);

            foreach (AttackSelection selection in selections)
            {
                if (selection == null)
                {
                    throw new ArgumentException(
                        "Attack selections cannot be null.",
                        nameof(selections));
                }

                if (!selectedIds.Add(
                    selection.CardInstanceId))
                {
                    throw new ArgumentException(
                        "An attack card cannot be selected twice.",
                        nameof(selections));
                }

                copiedSelections.Add(selection);
            }

            Selections =
                copiedSelections.AsReadOnly();
        }
    }
}
