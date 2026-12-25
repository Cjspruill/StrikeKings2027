using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class StartingHandInitializationResult
    {
        public int OwnerId { get; }

        public StartingHandInitializationOutcome Outcome
        {
            get;
        }

        public IReadOnlyList<CardInstance> DrawnCards
        {
            get;
        }

        public int DrawnCount =>
            DrawnCards.Count;

        public bool Success =>
            Outcome ==
            StartingHandInitializationOutcome.Initialized;

        internal StartingHandInitializationResult(
            int ownerId,
            StartingHandInitializationOutcome outcome,
            IReadOnlyList<CardInstance> drawnCards)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            if (drawnCards == null)
            {
                throw new ArgumentNullException(
                    nameof(drawnCards));
            }

            OwnerId = ownerId;
            Outcome = outcome;

            DrawnCards =
                new List<CardInstance>(drawnCards)
                    .AsReadOnly();
        }
    }
}