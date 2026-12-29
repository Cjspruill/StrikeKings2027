using System;

namespace StrikeKings.Core
{
    internal sealed class SpecialAllowanceTracker
    {
        private int usageRoundNumber;

        private int playerOneUses;
        private int playerTwoUses;

        internal MatchState Match { get; }

        internal SpecialAllowanceTracker(
            MatchState match)
        {
            Match = match ??
                throw new ArgumentNullException(
                    nameof(match));
        }

        internal bool TryGetAllowance(
            int playerId,
            out int allowance,
            out int committedUses)
        {
            allowance = 0;
            committedUses = 0;

            if (!Match.IsActive ||
                Match.RoundNumber <= 0 ||
                !Match.TryGetPlayer(
                    playerId,
                    out PlayerState player) ||
                player.IsDisposed ||
                !player.IsActive)
            {
                return false;
            }

            allowance =
                player.AbilityResolver
                    .GetRegularSpecialAllowance();

            if (usageRoundNumber == Match.RoundNumber)
            {
                committedUses =
                    playerId == Match.PlayerOne.PlayerId
                        ? playerOneUses
                        : playerTwoUses;
            }

            return true;
        }

        internal bool CanCommit(
            int playerId,
            int expectedTurnNumber,
            int expectedRoundNumber)
        {
            return expectedTurnNumber ==
                       Match.TurnNumber &&
                   expectedRoundNumber ==
                       Match.RoundNumber &&
                   TryGetAllowance(
                       playerId,
                       out int allowance,
                       out int committedUses) &&
                   committedUses < allowance;
        }

        internal bool TryRecordCommittedUse(
            int playerId,
            int expectedTurnNumber,
            int expectedRoundNumber)
        {
            if (!CanCommit(
                playerId,
                expectedTurnNumber,
                expectedRoundNumber))
            {
                return false;
            }

            if (usageRoundNumber != Match.RoundNumber)
            {
                usageRoundNumber = Match.RoundNumber;

                playerOneUses = 0;
                playerTwoUses = 0;
            }

            if (playerId == Match.PlayerOne.PlayerId)
            {
                playerOneUses++;
            }
            else
            {
                playerTwoUses++;
            }

            return true;
        }
    }
}