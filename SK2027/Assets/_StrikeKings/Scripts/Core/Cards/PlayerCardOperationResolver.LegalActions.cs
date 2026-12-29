namespace StrikeKings.Core
{
    public sealed partial class PlayerCardOperationResolver
    {
        // Unlike CanResolveCleanupExchange(turn, failed), this query
        // includes the explicit null selection that closes the step.
        internal bool CanResolveCleanupExchangeDecision(
            int turnNumber, bool failedNowOrNever, int? selectedInstanceId)
        {
            if (GetOperationBlockReason().HasValue ||
                turnNumber < 0 ||
                turnNumber <= lastResolvedCleanupExchangeTurn)
            {
                return false;
            }

            if (!selectedInstanceId.HasValue)
                return true;

            if (failedNowOrNever)
                return false;

            foreach (CardInstance card in GetEligibleCleanupExchangeCards(
                         turnNumber, failedNowOrNever))
            {
                if (card.InstanceId == selectedInstanceId.Value)
                    return true;
            }

            return false;
        }
    }
}
