using System;

namespace StrikeKings.Core
{
    // P09 -> P04 bridge. Heuristic units, not authoritative costs,
    // damage, eligibility or difficulty-dependent gameplay rules.
    internal static class AIAttackRanking
    {
        internal const int AttackPreference = 400;
        internal const int DamageWeight = 10;
        internal const int EnergyUnitPenalty = 8;
        internal const int UnexecutedCardPenalty = 30;
        internal const int MaximumScoredDamage = 100;

        internal static AIDecisionScore Score(AIAttackEstimate estimate)
        {
            if (estimate == null)
                throw new ArgumentNullException(nameof(estimate));

            var command = estimate.Command;
            if (command.Type != GameCommandType.DeclareAttackSequence ||
                command.AttackSequence == null)
                throw new ArgumentException("An ordinary attack estimate is required.", nameof(estimate));

            return Score(estimate.ExpectedModifiedDamage, estimate.ExpectedEnergySpent,
                estimate.ExpectedAttempts, command.AttackSequence.Count);
        }

        internal static AIDecisionScore Score(decimal expectedDamage, decimal expectedEnergy,
            decimal expectedAttempts, int committedCount)
        {
            if (committedCount < 1 || committedCount > AttackSequenceSelection.MaximumCardCount)
                throw new ArgumentOutOfRangeException(nameof(committedCount));
            if (expectedDamage < 0m)
                throw new ArgumentOutOfRangeException(nameof(expectedDamage));
            if (expectedEnergy < 0m)
                throw new ArgumentOutOfRangeException(nameof(expectedEnergy));
            if (expectedAttempts < 0m)
                throw new ArgumentOutOfRangeException(nameof(expectedAttempts));

            // Cap before multiplying. Preserve the previous per-card upper
            // bound of six energy penalty units, now on expected paid energy
            // rather than the sum of printed costs.
            int damage = Round(Math.Min(MaximumScoredDamage, expectedDamage) * DamageWeight);
            int energy = Round(Math.Min(6m * committedCount, expectedEnergy) * EnergyUnitPenalty);
            // Decimal branch summation can differ from an integer by a tiny
            // rounding residue. Clamp to the physical card-count range.
            decimal unexecuted = committedCount - Math.Min(committedCount, expectedAttempts);
            int risk = Round(unexecuted * UnexecutedCardPenalty);

            // No preference for committing extra cards just for their count.
            // Profile weights apply once in AIDecisionScore.Total.
            return new AIDecisionScore(AttackPreference + damage,
                energy: -energy, risk: risk);
        }

        private static int Round(decimal value)
            => (int)Math.Round(value, 0, MidpointRounding.AwayFromZero);
    }
}
