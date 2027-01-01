using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // P04: stateless scoring/ranking of P03's permitted candidate subset.
    // No engine state, RNG, command submission, clocks, or hidden data.
    // P09 supplies isolated ordinary-attack projections to the default policy.
    internal sealed class AIDecisionEngine
    {
        private readonly Func<PlayerDecisionSnapshot, AIDifficultyProfile,
            GameCommand, AIDecisionScore> score;

        internal AIDecisionEngine(Func<PlayerDecisionSnapshot, AIDifficultyProfile,
            GameCommand, AIDecisionScore> scorer = null)
        {
            score = scorer;
        }

        internal GameCommand Select(PlayerDecisionSnapshot decision,
            AIDifficultyProfile profile, IReadOnlyList<GameCommand> candidates)
        {
            AIScoredDecision best = null;
            foreach (AIScoredDecision item in Evaluate(decision, profile, candidates))
            {
                // First in original P05 order wins equal totals, including
                // all-negative values. Command GUID is never a tiebreaker.
                if (best == null || item.Total > best.Total)
                    best = item;
            }

            return best?.Command;
        }

        // Expose immutable score breakdowns for tests/diagnostics. A score
        // never expands legality; P03 and P07 independently revalidate.
        internal IReadOnlyList<AIScoredDecision> Evaluate(
            PlayerDecisionSnapshot decision, AIDifficultyProfile profile,
            IReadOnlyList<GameCommand> candidates)
        {
            if (decision == null || profile == null || candidates == null ||
                !decision.Context.IsValid || !decision.LegalActions.HasActions)
                return Array.Empty<AIScoredDecision>();

            var results = new List<AIScoredDecision>();
            var permitted = new HashSet<GameCommand>(candidates);
            // Per-evaluation cache only. Never retain historical snapshots or
            // their projections in the engine, and never evaluate attacks for
            // a custom scorer or a non-attack decision.
            Dictionary<GameCommand, AIAttackEstimate> attackEstimates = null;

            // Iterate original P05 order, not caller subset order. Accept
            // only actual offered objects, even if a fabricated command
            // has the same payload or GUID. Remove avoids duplicates.
            for (int index = 0; index < decision.LegalActions.Commands.Count; index++)
            {
                GameCommand offered = decision.LegalActions.Commands[index];
                if (!permitted.Remove(offered) || !decision.IsSelectableAction(index) ||
                    !IsCandidate(decision, profile, offered))
                    continue;

                AIDecisionScore contribution;
                if (score != null)
                {
                    contribution = score(decision, profile, offered);
                }
                else if (offered.Type == GameCommandType.DeclareAttackSequence)
                {
                    if (attackEstimates == null)
                    {
                        attackEstimates = new Dictionary<GameCommand, AIAttackEstimate>();
                        foreach (var estimate in AIAttackPlanner.Evaluate(decision, profile))
                            attackEstimates[estimate.Command] = estimate;
                    }

                    // A missing/invalid detached estimate is not permission
                    // to guess card values or fall back to printed costs.
                    if (!attackEstimates.TryGetValue(offered, out var attack))
                        continue;

                    contribution = AIAttackRanking.Score(attack);
                }
                else
                {
                    contribution = ScoreFoundation(decision, profile, offered);
                }

                results.Add(new AIScoredDecision(offered, contribution, profile));
            }

            // P05 represents required cleanup as a compact exact selection,
            // including zero. Do not enumerate combinatorial alternatives.
            // Use the existing stable eligible order until retention scoring.
            if (decision.Reaction == null)
            {
                var cleanup = CreateCleanupCandidate(decision);
                if (cleanup != null)
                    results.Add(new AIScoredDecision(cleanup,
                        score != null ? score(decision, profile, cleanup) :
                            ScoreFoundation(decision, profile, cleanup), profile));
            }

            return results.AsReadOnly();
        }

        private static bool IsCandidate(PlayerDecisionSnapshot decision,
            AIDifficultyProfile profile, GameCommand command)
        {
            if (command == null || command.PlayerId != decision.PlayerId ||
                command.Context != decision.Context ||
                !TryBasePreference(command, out _))
                return false;

            if (decision.Reaction != null)
                return command.IsReactionCommand &&
                    command.ReactionWindowId == decision.Reaction.WindowId;
            if (command.IsReactionCommand ||
                command.Type == GameCommandType.ResolveMandatoryCleanup)
                return false;

            return command.Type != GameCommandType.DeclareAttackSequence ||
                (command.AttackSequence != null &&
                 command.AttackSequence.Count <= profile.MaximumCommittedOrdinaryAttacks);
        }

        private static GameCommand CreateCleanupCandidate(PlayerDecisionSnapshot decision)
        {
            var actions = decision.LegalActions;
            if (!actions.RequiredCleanupDiscardCount.HasValue)
                return null;

            int count = actions.RequiredCleanupDiscardCount.Value;
            var eligible = actions.EligibleMandatoryCleanupCardIds;
            if (count < 0 || count > eligible.Count)
                return null;

            var ids = new List<int>(count);
            for (int i = 0; i < count; i++)
                ids.Add(eligible[i]);

            return actions.ContainsMandatoryCleanupSelection(ids)
                ? actions.CreateMandatoryCleanupCommand(Guid.NewGuid(), ids)
                : null;
        }

        // Resource evaluation uses only detached visible values.
        // Reaction scoring uses only visible, authorized choices.
        private static AIDecisionScore ScoreFoundation(PlayerDecisionSnapshot decision,
            AIDifficultyProfile profile, GameCommand command)
        {
            TryBasePreference(command, out int preference);
            var resource = AIResourceEvaluation.Score(decision, command, preference);
            return AISpecialReactionEvaluation.Score(decision, command, resource);
        }

        private static bool TryBasePreference(GameCommand command, out int preference)
        {
            preference = 0;
            if (command == null)
                return false;

            switch (command.Type)
            {
                case GameCommandType.ConfirmReactionReadiness: preference = 1000; break;
                case GameCommandType.ClaimReaction: preference = 900; break;
                case GameCommandType.SelectReactionChoice: preference = 800; break;
                case GameCommandType.DeclineReaction: preference = 700; break;
                case GameCommandType.RetrieveDiscardedEnergy: preference = 600; break;
                case GameCommandType.ResolveMandatoryCleanup: preference = 550; break;
                case GameCommandType.PlaceEnergy: preference = 500; break;
                case GameCommandType.DeclareAttackSequence:
                    if (command.AttackSequence == null)
                        return false;
                    preference = AIAttackRanking.AttackPreference;
                    break;
                case GameCommandType.PlayNowOrNever: preference = 300; break;
                case GameCommandType.ResolveCleanupExchange:
                    preference = command.CardInstanceId.HasValue ? 0 : 200;
                    break;
                case GameCommandType.BeginDraw:
                case GameCommandType.CompleteEnergyPhase:
                case GameCommandType.CompleteAttackPhase:
                case GameCommandType.CompleteEndPhase:
                    preference = 100;
                    break;
                default: return false;
            }

            return true;
        }
    }
}

