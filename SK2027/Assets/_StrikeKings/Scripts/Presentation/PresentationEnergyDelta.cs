using System;
using System.Collections.Generic;
using System.Linq;

namespace StrikeKings.Presentation
{
    // Exact public energy-zone membership difference, not a gameplay transaction.
    // Leaving the zone does not itself prove the destination.
    public sealed class PresentationEnergyDelta
    {
        public bool RequiresBoardResync { get; }
        public IReadOnlyList<PresentationEnergyCard> Entered { get; }
        public IReadOnlyList<PresentationEnergyCard> Left { get; }

        private PresentationEnergyDelta(bool resync,
            IEnumerable<PresentationEnergyCard> entered = null,
            IEnumerable<PresentationEnergyCard> left = null)
        {
            RequiresBoardResync = resync;
            Entered = Array.AsReadOnly(entered?.ToArray() ?? Array.Empty<PresentationEnergyCard>());
            Left = Array.AsReadOnly(left?.ToArray() ?? Array.Empty<PresentationEnergyCard>());
        }

        public static PresentationEnergyDelta Compare(PresentationBoardSnapshot before,
            PresentationBoardSnapshot after)
        {
            if (before == null || after == null || before.MatchId != after.MatchId)
                return new PresentationEnergyDelta(true);

            var previous = Cards(before).ToArray();
            var current = Cards(after).ToArray();
            // Include owner in the membership key so an ownership transition
            // would remove from one seat and add to the other.
            return new PresentationEnergyDelta(false,
                current.Where(card => !previous.Any(old => SameMembership(old, card))),
                previous.Where(card => !current.Any(now => SameMembership(now, card))));
        }

        private static IEnumerable<PresentationEnergyCard> Cards(PresentationBoardSnapshot board)
            => board.PlayerOne.EnergyCards.Concat(board.PlayerTwo.EnergyCards);

        private static bool SameMembership(PresentationEnergyCard a, PresentationEnergyCard b)
            => a.Identity == b.Identity && a.OwnerId == b.OwnerId;
    }
}
