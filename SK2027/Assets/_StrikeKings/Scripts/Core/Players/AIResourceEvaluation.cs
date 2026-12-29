using System;

namespace StrikeKings.Core
{
    // Heuristic units, not actual costs or legality. Printed costs are
    // intentionally estimates until P09 evaluates effective modifiers.
    internal static class AIResourceEvaluation
    {
        internal static int EnergyGain(int available)
        {
            return 12 + 8 * (6 - Math.Max(0, Math.Min(6, available)));
        }

        internal static int PrintedCostPenalty(int cost)
        {
            return 8 * Math.Max(0, Math.Min(6, cost));
        }

        internal static int AllEnergyRisk(int available)
        {
            return 10 * Math.Max(0, Math.Min(6, available));
        }

        internal static AIDecisionScore Score(PlayerDecisionSnapshot decision,
            GameCommand command, int preference)
        {
            if (decision.Reaction != null || !decision.PrivateCardsVisible)
                return new AIDecisionScore(preference);

            switch (command.Type)
            {
                case GameCommandType.PlaceEnergy:
                    return new AIDecisionScore(preference,
                        energy: EnergyGain(decision.Self.AvailableEnergy));
                case GameCommandType.RetrieveDiscardedEnergy:
                    // Retrieval adds a card, not immediately spendable Energy.
                    return new AIDecisionScore(preference, energy: 12);
                case GameCommandType.DeclareAttackSequence:
                    int penalty = 0;
                    foreach (var selection in command.AttackSequence.Selections)
                    {
                        var card = decision.FindOwnCard(selection.CardInstanceId);
                        if (card != null && card.PrintedEnergyCost.HasValue)
                            penalty += PrintedCostPenalty(card.PrintedEnergyCost.Value);
                    }
                    return new AIDecisionScore(preference, energy: -penalty);
                case GameCommandType.PlayNowOrNever:
                    return new AIDecisionScore(preference,
                        risk: AllEnergyRisk(decision.Self.AvailableEnergy));
                default:
                    return new AIDecisionScore(preference);
            }
        }
    }
}
