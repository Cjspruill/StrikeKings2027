using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class EffectCardTransferResult
    {
        public int OwnerId { get; }

        public PlayerCardOperationOutcome Outcome
        {
            get;
        }

        public IReadOnlyList<CardInstance> AffectedCards
        {
            get;
        }

        public int AffectedCount =>
            AffectedCards.Count;

        public bool Success =>
            Outcome ==
                PlayerCardOperationOutcome.Completed;

        internal EffectCardTransferResult(
            int ownerId,
            PlayerCardOperationOutcome outcome,
            IReadOnlyList<CardInstance> affectedCards = null)
        {
            OwnerId = ownerId;

            Outcome = outcome;

            AffectedCards =
                new List<CardInstance>(
                    affectedCards ??
                        Array.Empty<CardInstance>())
                    .AsReadOnly();
        }
    }
}