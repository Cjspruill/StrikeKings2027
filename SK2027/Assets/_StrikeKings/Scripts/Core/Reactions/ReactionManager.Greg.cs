using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal sealed partial class ReactionManager
    {
        private bool TryContinueClaimedWindowAfterFinalization(
            int expectedWindowId,
            ReactionChoice completedChoice,
            SpecialCardFinalization finalization)
        {
            // V25: exactly one continuation per claimed
            // window, and only with remaining Special budget.
            // Finalization, not effect success, consumes a use.
            if (!MatchesWindow(expectedWindowId) ||
                completedSpecials.Count != 0 ||
                finalization == null ||
                finalization.RequiresDeckExhaustionVictory ||
                !IsUsableContext(activeContext))
            {
                return false;
            }

            if (!ReferenceEquals(
                    finalization.Commitment,
                    pendingCommitment) ||
                !pendingCommitment.IsFinalized ||
                finalization.PlayerId !=
                    activeContext.AuthorizedPlayerId ||
                finalization.CardInstanceId !=
                    completedChoice.CardInstanceId ||
                finalization.Choice != completedChoice.Choice)
            {
                return false;
            }

            if (!controller.SpecialCards.Allowances
                    .TryGetAllowance(
                        activeContext.AuthorizedPlayerId,
                        out int allowance,
                        out int committedUses) ||
                allowance <= 1 ||
                committedUses < 1 ||
                committedUses >= allowance)
            {
                return false;
            }

            // Rebuild offers from the live match rather than
            // the pre-claim hand snapshot. Timing, resources,
            // ownership and card legality are revalidated.
            var nextChoices = new List<ReactionChoice>();

            foreach (ReactionChoice choice in
                     validator.GetEligibleChoices(activeContext))
            {
                if (choice.CardInstanceId ==
                    completedChoice.CardInstanceId)
                {
                    continue;
                }

                nextChoices.Add(choice);
            }

            if (nextChoices.Count == 0)
            {
                return false;
            }

            if (!activeWindow.TryContinueAfterResolution(
                    expectedWindowId,
                    completedChoice,
                    nextChoices))
            {
                throw new InvalidOperationException(
                    "Unable to continue a finalized " +
                    "Special reaction.");
            }

            return true;
        }
    }
}
