using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal enum AIAttackSimulationStop
    {
        Completed,
        InsufficientEnergy,
        SubstitutionRejected,
        PlanningHorizon
    }

    // Value-only state of one hypothetical path. No live player, RNG,
    // effect instance, card collection, or command is stored.
    internal readonly struct AIAttackSimulationState
    {
        internal int Attempts { get; }
        internal int EnergyRemaining { get; }
        internal long PreDefenseDamage { get; }
        internal int ContactMask { get; }
        internal bool ChainCanContinue { get; }
        internal bool RollBonusRemaining { get; }
        internal bool DamageBonusRemaining { get; }
        internal bool StaggerRemaining { get; }

        internal AIAttackSimulationState(int attempts, int energy, long damage,
            int contacts, bool chain, bool roll, bool bonus, bool stagger)
        {
            Attempts = attempts;
            EnergyRemaining = energy;
            PreDefenseDamage = damage;
            ContactMask = contacts;
            ChainCanContinue = chain;
            RollBonusRemaining = roll;
            DamageBonusRemaining = bonus;
            StaggerRemaining = stagger;
        }
    }

    internal readonly struct AIAttackSimulationOutcome
    {
        internal AIAttackSimulationState State { get; }
        internal AIAttackSimulationStop Stop { get; }
        // Integer weights on a common denominator, not sampled dice.
        internal int Weight { get; }
        internal int TotalWeight { get; }
        internal decimal Probability => (decimal)Weight / TotalWeight;

        internal AIAttackSimulationOutcome(AIAttackSimulationState state,
            AIAttackSimulationStop stop, int weight, int totalWeight)
        {
            State = state;
            Stop = stop;
            Weight = weight;
            TotalWeight = totalWeight;
        }
    }

    internal sealed class AIAttackSimulationResult
    {
        internal int CommittedCount { get; }
        internal int EvaluatedDepth { get; }
        internal int TotalWeight { get; }
        internal IReadOnlyList<AIAttackSimulationOutcome> Outcomes { get; }
        internal AIAttackProjection Projection { get; }
        internal decimal HorizonProbability { get; }
        internal decimal ExpectedUnexaminedCards { get; }
        internal decimal ExpectedRejectedCards { get; }

        internal AIAttackSimulationResult(int count, int depth, int initialEnergy,
            int totalWeight, List<AIAttackSimulationOutcome> outcomes)
        {
            CommittedCount = count;
            EvaluatedDepth = depth;
            TotalWeight = totalWeight;
            Outcomes = new List<AIAttackSimulationOutcome>(outcomes).AsReadOnly();

            long damage = 0, energy = 0, attempts = 0;
            int complete = 0, horizon = 0, unexamined = 0, rejected = 0, sum = 0;
            foreach (var outcome in Outcomes)
            {
                int w = outcome.Weight;
                var state = outcome.State;
                sum += w;
                damage += state.PreDefenseDamage * w;
                energy += (long)(initialEnergy - state.EnergyRemaining) * w;
                attempts += (long)state.Attempts * w;
                if (outcome.Stop == AIAttackSimulationStop.Completed)
                    complete += w;
                else if (outcome.Stop == AIAttackSimulationStop.PlanningHorizon)
                {
                    horizon += w;
                    unexamined += (count - state.Attempts) * w;
                }
                else
                    rejected += (count - state.Attempts) * w;
            }

            if (sum != totalWeight)
                throw new InvalidOperationException("Simulation probability mass was not conserved.");

            Projection = new AIAttackProjection((decimal)damage / totalWeight,
                (decimal)energy / totalWeight, (decimal)attempts / totalWeight,
                (decimal)complete / totalWeight);
            HorizonProbability = (decimal)horizon / totalWeight;
            ExpectedUnexaminedCards = (decimal)unexamined / totalWeight;
            ExpectedRejectedCards = (decimal)rejected / totalWeight;
        }
    }

    // Exact bounded lookahead of the current offered sequence only.
    // At depth d, at most 2^d leaves; each has an integer mass / 6^d.
    // Future reactions, newly applied effects, and victory are outside
    // this pre-defense model. No branches are executable game commands.
    internal static class AIAttackSimulation
    {
        internal static AIAttackSimulationResult Evaluate(
            IReadOnlyList<AIAttackProjectionCard> cards, int availableEnergy,
            AIAttackModifierProfile modifiers, int planningDepth)
        {
            if (cards == null) throw new ArgumentNullException(nameof(cards));
            if (cards.Count < 1 || cards.Count > AttackSequenceSelection.MaximumCardCount)
                throw new ArgumentOutOfRangeException(nameof(cards));
            if (availableEnergy < 0) throw new ArgumentOutOfRangeException(nameof(availableEnergy));
            if (planningDepth < 1) throw new ArgumentOutOfRangeException(nameof(planningDepth));

            // Freeze even caller-owned mutable lists before branching.
            var sequence = new List<AIAttackProjectionCard>(cards).ToArray();
            int depth = Math.Min(planningDepth, sequence.Length);
            int total = PowSix(depth);
            var leaves = new List<AIAttackSimulationOutcome>(1 << depth);

            void Finish(AIAttackSimulationState state, int weight, AIAttackSimulationStop stop)
            {
                // Expand unused dice faces on early stops, so all leaf
                // weights share the same exact integer denominator.
                int normalized = weight * PowSix(depth - state.Attempts);
                leaves.Add(new AIAttackSimulationOutcome(state, stop, normalized, total));
            }

            void Walk(AIAttackSimulationState state, int weight)
            {
                if (weight == 0) return;
                int index = state.Attempts;
                if (index == sequence.Length)
                {
                    Finish(state, weight, AIAttackSimulationStop.Completed);
                    return;
                }
                if (index == depth)
                {
                    Finish(state, weight, AIAttackSimulationStop.PlanningHorizon);
                    return;
                }

                var card = sequence[index];
                bool linked = index > 0 && state.ChainCanContinue && !modifiers.Stunned &&
                    (modifiers.BurnOut || AttackLinkEvaluator.IsStandardTransition(
                        sequence[index - 1].Tier, card.Tier));

                // Final means the final card of the original declaration,
                // NEVER the final card considered at a truncated horizon.
                if (card.Substitution && (!linked || index != sequence.Length - 1 ||
                    modifiers.Ability != FighterAbilityType.AttackTierSubstitution))
                {
                    Finish(state, weight, AIAttackSimulationStop.SubstitutionRejected);
                    return;
                }

                var cost = AttackEnergyCostEvaluator.Evaluate(card.Cost, state.EnergyRemaining,
                    modifiers.Titan ? 1 : 0, modifiers.Special == SpecialType.Flow ? -1 : 0);
                if (!cost.CanAfford)
                {
                    Finish(state, weight, AIAttackSimulationStop.InsufficientEnergy);
                    return;
                }
                int paid = (int)cost.EffectiveCost;
                int missPaid = modifiers.PreserveOnMiss ? 0 : paid;

                var link = new AttackLinkEvaluation(linked
                    ? (modifiers.BurnOut ? AttackLinkOutcome.BurnOutLink : AttackLinkOutcome.StandardLink)
                    : AttackLinkOutcome.ChainUnavailable);
                var threshold = AccuracyThresholdEvaluator.Evaluate(card.Accuracy,
                    modifiers.Finisher == FinisherType.Rocked ? 1 : 0, link);
                int rollModifier = (state.RollBonusRemaining ? 1 : 0) +
                    (card.IsKick && modifiers.Ability == FighterAbilityType.IncreasedKickAccuracy ? 1 : 0);
                int hits = 0;
                for (int die = 1; die <= 6; die++)
                    if (threshold.BypassesRoll || die + rollModifier >= threshold.EffectiveThreshold)
                        hits++;

                long magnitude = AttackDamageMagnitudeEvaluator.Evaluate(card.Damage,
                    (modifiers.Titan ? 5 : 0) + (state.DamageBonusRemaining ? 5 : 0),
                    state.StaggerRemaining).DamageBeforeDefense;
                bool nextRoll = state.RollBonusRemaining && threshold.BypassesRoll;

                // Separate value-state for each branch: no shared mutation or RNG.
                Walk(new AIAttackSimulationState(index + 1, state.EnergyRemaining - paid,
                    state.PreDefenseDamage + magnitude, state.ContactMask | (1 << index),
                    state.ChainCanContinue && (index == 0 || linked),
                    nextRoll, false, false), weight * hits);
                Walk(new AIAttackSimulationState(index + 1, state.EnergyRemaining - missPaid,
                    state.PreDefenseDamage, state.ContactMask, false,
                    nextRoll, false, state.StaggerRemaining), weight * (6 - hits));
            }

            Walk(new AIAttackSimulationState(0, availableEnergy, 0L, 0, true,
                modifiers.RollBonus, modifiers.DamageBonus, modifiers.Stagger), 1);
            return new AIAttackSimulationResult(sequence.Length, depth, availableEnergy, total, leaves);
        }

        private static int PowSix(int exponent)
        {
            int value = 1;
            for (int i = 0; i < exponent; i++) value *= 6;
            return value;
        }
    }
}
