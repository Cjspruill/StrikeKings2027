using System;

namespace StrikeKings.Core
{
    public sealed class DiscardRetrievalResult
    {
        public int OwnerId { get; }

        public PlayerCardOperationOutcome Outcome
        {
            get;
        }

        public CardInstance RetrievedCard
        {
            get;
        }

        public bool AbilityConsumed { get; }

        public bool Success =>
            Outcome ==
            PlayerCardOperationOutcome.Completed;

        public int RetrievedCount =>
            RetrievedCard == null ? 0 : 1;

        internal DiscardRetrievalResult(
            int ownerId,
            PlayerCardOperationOutcome outcome,
            CardInstance retrievedCard = null,
            bool abilityConsumed = false)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            OwnerId = ownerId;
            Outcome = outcome;
            RetrievedCard = retrievedCard;
            AbilityConsumed = abilityConsumed;
        }
    }
}