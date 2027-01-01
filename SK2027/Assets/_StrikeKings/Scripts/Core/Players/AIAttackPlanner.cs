using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // P09: isolated depth-bounded estimates, not authoritative resolution.
    internal static class AIAttackPlanner
    {
        internal static decimal PrintedContactProbability(int accuracy)
        {
            if (accuracy < 0 || accuracy > 5)
                throw new ArgumentOutOfRangeException(nameof(accuracy));
            return accuracy == 0 ? 1m : (7m - accuracy) / 6m;
        }

        internal static decimal PrintedExpectedDamage(int accuracy, int damage)
        {
            if (damage < 0)
                throw new ArgumentOutOfRangeException(nameof(damage));
            return PrintedContactProbability(accuracy) * damage;
        }

        // A failed preceding contact removes the link bonus, not the next attempt.
        internal static decimal ConditionalContactProbability(int accuracy,
            decimal previousContact, bool canLink)
        {
            if (previousContact < 0m || previousContact > 1m)
                throw new ArgumentOutOfRangeException(nameof(previousContact));
            decimal independent = PrintedContactProbability(accuracy);
            if (!canLink) return independent;
            decimal linked = PrintedContactProbability(Math.Max(0, accuracy - 1));
            return previousContact * linked + (1m - previousContact) * independent;
        }

        // Evaluate only exact offered commands. No new sequences are generated.
        // Retain independent estimates alongside conditional chain estimates.
        internal static IReadOnlyList<AIAttackEstimate> Evaluate(
            PlayerDecisionSnapshot decision, AIDifficultyProfile profile)
        {
            var results = new List<AIAttackEstimate>();
            if (decision == null || profile == null ||
                !decision.Context.IsValid || decision.Context.Phase != MatchPhase.Attack ||
                !decision.PrivateCardsVisible ||
                decision.Reaction != null || decision.PlayerId != decision.TurnOwnerId)
                return results.AsReadOnly();

            var modifiers = AIAttackModifierProfile.From(decision);
            for (int index = 0; index < decision.LegalActions.Commands.Count; index++)
            {
                var command = decision.LegalActions.Commands[index];
                if (command == null || command.Type != GameCommandType.DeclareAttackSequence ||
                    command.PlayerId != decision.PlayerId || command.Context != decision.Context ||
                    command.AttackSequence == null ||
                    command.AttackSequence.Count > profile.MaximumCommittedOrdinaryAttacks ||
                    !decision.IsSelectableAction(index))
                    continue;

                decimal damage = 0m;
                decimal linkedDamage = 0m;
                decimal survivingChain = 0m;
                var projectedCards = new List<AIAttackProjectionCard>();
                AttackTier? previousTier = null;
                bool linksPrevented = modifiers.Stunned;
                long cost = 0;
                bool complete = true;
                foreach (var selection in command.AttackSequence.Selections)
                {
                    var card = decision.FindOwnCard(selection.CardInstanceId);
                    if (card == null || card.OwnerId != decision.PlayerId ||
                        card.Zone != CardZone.Hand || card.CardType != CardType.Attack ||
                        !card.PrintedAccuracy.HasValue ||
                        !card.PrintedDamage.HasValue || !card.PrintedEnergyCost.HasValue ||
                        card.PrintedAccuracy.Value < 0 || card.PrintedAccuracy.Value > 5 ||
                        card.PrintedDamage.Value < 0 || card.PrintedEnergyCost.Value < 0)
                    {
                        complete = false;
                        break;
                    }
                    damage += PrintedExpectedDamage(card.PrintedAccuracy.Value, card.PrintedDamage.Value);
                    bool canLink = !linksPrevented && previousTier.HasValue &&
                        ((previousTier.Value == AttackTier.Tier1 && selection.AssignedTier == AttackTier.Tier2) ||
                         (previousTier.Value == AttackTier.Tier2 && selection.AssignedTier == AttackTier.Tier3));
                    decimal contact = ConditionalContactProbability(card.PrintedAccuracy.Value,
                        survivingChain, canLink);
                    linkedDamage += contact * card.PrintedDamage.Value;
                    survivingChain = !previousTier.HasValue ? contact :
                        canLink ? survivingChain * PrintedContactProbability(
                            Math.Max(0, card.PrintedAccuracy.Value - 1)) : 0m;
                    projectedCards.Add(new AIAttackProjectionCard(card.PrintedAccuracy.Value,
                        card.PrintedDamage.Value, card.PrintedEnergyCost.Value,
                        selection.AssignedTier, card.Classification == AttackClassification.Kick,
                        selection.RequestsTierSubstitution));
                    previousTier = selection.AssignedTier;
                    cost += card.PrintedEnergyCost.Value;
                }
                if (complete && projectedCards.Count > 0)
                {
                    var simulation = AIAttackSimulation.Evaluate(projectedCards,
                        decision.Self.AvailableEnergy, modifiers, profile.PlanningDepth);
                    results.Add(new AIAttackEstimate(command, damage, cost, linkedDamage,
                        simulation.Projection, simulation));
                }
            }
            return results.AsReadOnly();
        }
    }

    internal sealed class AIAttackEstimate
    {
        internal GameCommand Command { get; }
        internal decimal ExpectedPrintedDamage { get; }
        internal long PrintedEnergyCost { get; }
        internal decimal ExpectedChainAdjustedDamage { get; }

        internal decimal ExpectedModifiedDamage { get; }
        internal decimal ExpectedEnergySpent { get; }
        internal decimal ExpectedAttempts { get; }
        internal decimal CompletionProbability { get; }

        // Complete frozen diagnostics, including horizon versus true rejection.
        // Legacy constructor callers may omit simulation.
        internal AIAttackSimulationResult Simulation { get; }
        internal int EvaluatedDepth => Simulation?.EvaluatedDepth ?? 0;
        internal decimal HorizonProbability => Simulation?.HorizonProbability ?? 0m;

        internal AIAttackEstimate(GameCommand command, decimal damage, long cost, decimal linkedDamage,
            AIAttackProjection projection = default, AIAttackSimulationResult simulation = null)
        {
            Command = command ?? throw new ArgumentNullException(nameof(command));
            ExpectedPrintedDamage = damage;
            PrintedEnergyCost = cost;
            ExpectedChainAdjustedDamage = linkedDamage;
            Simulation = simulation;
            ExpectedModifiedDamage = projection.ExpectedDamage;
            ExpectedEnergySpent = projection.ExpectedEnergySpent;
            ExpectedAttempts = projection.ExpectedAttempts;
            CompletionProbability = projection.CompletionProbability;
        }
    }
}

