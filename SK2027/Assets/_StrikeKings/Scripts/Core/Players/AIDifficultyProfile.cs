using System;

namespace StrikeKings.Core
{
    // P08: approved initial decision parameters, not gameplay modifiers.
    // Hard uses the existing game cap. No profile changes P05 legality.
    // The three default profiles are process-lifetime immutable values.
    // Preserve their identity and avoid requiring Unity lifecycle attributes
    // in the engine-independent rules layer.
#pragma warning disable UAL0010, UAL0013
    internal sealed class AIDifficultyProfile
    {
        internal AIDifficulty Difficulty { get; }
        internal int MaximumCommittedOrdinaryAttacks { get; }
        internal int PlanningDepth { get; }
        internal int EnergyManagementWeight { get; }
        internal int SpecialEvaluationWeight { get; }
        internal int ReactionEvaluationWeight { get; }
        internal int RiskEvaluationWeight { get; }

        internal AIDifficultyProfile(AIDifficulty difficulty,
            int maximumCommittedOrdinaryAttacks, int planningDepth,
            int energyManagementWeight, int specialEvaluationWeight,
            int reactionEvaluationWeight, int riskEvaluationWeight)
        {
            if (difficulty != AIDifficulty.Easy &&
                difficulty != AIDifficulty.Medium && difficulty != AIDifficulty.Hard)
                throw new ArgumentOutOfRangeException(nameof(difficulty));

            // Configurable lower caps may be used in controlled development
            // experiments; no profile may exceed its approved ceiling.
            int ceiling = difficulty == AIDifficulty.Easy ? 1 :
                difficulty == AIDifficulty.Medium ? 2 : AttackSequenceSelection.MaximumCardCount;
            if (maximumCommittedOrdinaryAttacks < 1 ||
                maximumCommittedOrdinaryAttacks > ceiling)
                throw new ArgumentOutOfRangeException(nameof(maximumCommittedOrdinaryAttacks));
            if (planningDepth < 1)
                throw new ArgumentOutOfRangeException(nameof(planningDepth));
            ValidateWeight(energyManagementWeight, nameof(energyManagementWeight));
            ValidateWeight(specialEvaluationWeight, nameof(specialEvaluationWeight));
            ValidateWeight(reactionEvaluationWeight, nameof(reactionEvaluationWeight));
            ValidateWeight(riskEvaluationWeight, nameof(riskEvaluationWeight));

            Difficulty = difficulty;
            MaximumCommittedOrdinaryAttacks = maximumCommittedOrdinaryAttacks;
            PlanningDepth = planningDepth;
            EnergyManagementWeight = energyManagementWeight;
            SpecialEvaluationWeight = specialEvaluationWeight;
            ReactionEvaluationWeight = reactionEvaluationWeight;
            RiskEvaluationWeight = riskEvaluationWeight;
        }

        private static readonly AIDifficultyProfile Easy = new AIDifficultyProfile(
            AIDifficulty.Easy, 1, 1, 25, 25, 30, 20);
        private static readonly AIDifficultyProfile Medium = new AIDifficultyProfile(
            AIDifficulty.Medium, 2, 2, 60, 60, 65, 55);
        private static readonly AIDifficultyProfile Hard = new AIDifficultyProfile(
            AIDifficulty.Hard, AttackSequenceSelection.MaximumCardCount, 3, 100, 100, 100, 100);

#pragma warning restore UAL0010, UAL0013

        internal static AIDifficultyProfile GetDefault(AIDifficulty difficulty)
        {
            switch (difficulty)
            {
                case AIDifficulty.Easy: return Easy;
                case AIDifficulty.Medium: return Medium;
                case AIDifficulty.Hard: return Hard;
                default: throw new ArgumentOutOfRangeException(nameof(difficulty));
            }
        }

        private static void ValidateWeight(int weight, string parameter)
        {
            // Relative values deliberately have no percentage semantics.
            if (weight < 0)
                throw new ArgumentOutOfRangeException(parameter);
        }
    }
}

