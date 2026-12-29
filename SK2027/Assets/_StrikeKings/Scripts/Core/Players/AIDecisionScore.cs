using System;

namespace StrikeKings.Core
{
    // P04: immutable, signed benefits and nonnegative risk penalty.
    // These are heuristic units, never changes to actual game resources.
    internal readonly struct AIDecisionScore
    {
        internal int BasePreference { get; }
        internal int Energy { get; }
        internal int Special { get; }
        internal int Reaction { get; }
        internal int Risk { get; }

        internal AIDecisionScore(int basePreference, int energy = 0,
            int special = 0, int reaction = 0, int risk = 0)
        {
            if (risk < 0)
                throw new ArgumentOutOfRangeException(nameof(risk));

            BasePreference = basePreference;
            Energy = energy;
            Special = special;
            Reaction = reaction;
            Risk = risk;
        }

        // Fixed normalization makes 100 a reference weight, not a
        // probability or clamp. Cast before multiplying to avoid integer
        // overflow even for the full supported int configuration range.
        internal decimal Total(AIDifficultyProfile profile)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));

            return BasePreference +
                ((decimal)Energy * profile.EnergyManagementWeight +
                 (decimal)Special * profile.SpecialEvaluationWeight +
                 (decimal)Reaction * profile.ReactionEvaluationWeight -
                 (decimal)Risk * profile.RiskEvaluationWeight) / 100m;
        }
    }

    // Historical evaluation of an immutable, authorized command.
    // This is a diagnostic result, not permission to dispatch it.
    internal sealed class AIScoredDecision
    {
        internal GameCommand Command { get; }
        internal AIDecisionScore Score { get; }
        internal decimal Total { get; }

        internal AIScoredDecision(GameCommand command, AIDecisionScore score,
            AIDifficultyProfile profile)
        {
            Command = command ?? throw new ArgumentNullException(nameof(command));
            Score = score;
            Total = score.Total(profile);
        }
    }
}
