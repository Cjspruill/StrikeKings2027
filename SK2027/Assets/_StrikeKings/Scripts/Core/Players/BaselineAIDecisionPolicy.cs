using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // Temporary deterministic smoke-test policy. P04 will supply tactical
    // evaluation and P09 planning. These priorities are NOT balance rules.
    // No RNG, hidden data, delay, mutable engine access or auto-dispatch.
    internal static class BaselineAIDecisionPolicy
    {
        internal static GameCommand Select(PlayerDecisionSnapshot decision,
            AIDifficultyProfile profile, IReadOnlyList<GameCommand> candidates)
        {
            GameCommand best = null;
            int bestPriority = int.MinValue;

            // A reaction is an independent decision, even off-turn.
            // Before claiming, the only inputs are visible claim controls.
            foreach (GameCommand candidate in candidates)
            {
                if (decision.Reaction != null && !candidate.IsReactionCommand)
                    continue;

                int priority = Priority(candidate);
                if (priority > bestPriority)
                {
                    best = candidate;
                    bestPriority = priority;
                }
            }

            // P05 represents exact mandatory cleanup without enumerating
            // combinations (including the required empty selection).
            // Prefer a legal Cyrus retrieval first, if offered.
            if (decision.Reaction == null &&
                decision.LegalActions.RequiredCleanupDiscardCount.HasValue &&
                (best == null || best.Type != GameCommandType.RetrieveDiscardedEnergy))
            {
                int count = decision.LegalActions.RequiredCleanupDiscardCount.Value;
                var eligible = decision.LegalActions.EligibleMandatoryCleanupCardIds;
                if (count < 0 || count > eligible.Count)
                    return null;

                var selected = new List<int>(count);
                for (int i = 0; i < count; i++)
                    selected.Add(eligible[i]);

                return decision.LegalActions.ContainsMandatoryCleanupSelection(selected)
                    ? decision.LegalActions.CreateMandatoryCleanupCommand(Guid.NewGuid(), selected)
                    : null;
            }

            return best;
        }

        private static int Priority(GameCommand command)
        {
            switch (command.Type)
            {
                case GameCommandType.ConfirmReactionReadiness: return 1000;
                case GameCommandType.ClaimReaction: return 900;
                case GameCommandType.SelectReactionChoice: return 800;
                case GameCommandType.DeclineReaction: return 700;
                case GameCommandType.RetrieveDiscardedEnergy: return 600;
                case GameCommandType.PlaceEnergy: return 500;
                case GameCommandType.DeclareAttackSequence:
                    return 400 + command.AttackSequence.Count;
                // Now or Never replaces an attack; no ordinary card cap
                // is applied. Baseline uses it only if no ordinary attack.
                case GameCommandType.PlayNowOrNever: return 300;
                case GameCommandType.ResolveCleanupExchange:
                    return command.CardInstanceId.HasValue ? 0 : 200;
                case GameCommandType.BeginDraw:
                case GameCommandType.CompleteEnergyPhase:
                case GameCommandType.CompleteAttackPhase:
                case GameCommandType.CompleteEndPhase:
                    return 100;
                default: return int.MinValue;
            }
        }
    }
}
