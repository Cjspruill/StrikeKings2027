using System;

namespace StrikeKings.Core
{
    // Heuristic values only; never authorizes or executes a Special.
    internal static class AISpecialReactionEvaluation
    {
        internal static int MissingDurabilityBenefit(int current, int maximum)
        {
            return (int)Math.Min(40L, Math.Max(0L, (long)maximum - current) * 4L);
        }

        internal static int ReplacementRisk(bool hasActiveSpecial)
        {
            return hasActiveSpecial ? 35 : 0;
        }

        internal static AIDecisionScore Score(PlayerDecisionSnapshot decision,
            GameCommand command, AIDecisionScore baseline)
        {
            if (decision.Reaction == null)
                return baseline;
            if (command.Type == GameCommandType.ClaimReaction)
                return new AIDecisionScore(baseline.BasePreference,
                    baseline.Energy, baseline.Special, 10, baseline.Risk);
            if (command.Type != GameCommandType.SelectReactionChoice ||
                !decision.PrivateCardsVisible || !command.SelectedReactionChoice.HasValue)
                return baseline;
            var card = decision.FindOwnCard(command.SelectedReactionChoice.Value.CardInstanceId);
            if (card == null || !card.Special.HasValue)
                return baseline;
            int benefit = 20;
            int reaction = 10;
            int risk = ReplacementRisk(decision.Self.ActiveSpecial != null &&
                card.Special.Value == SpecialType.Flow);
            switch (card.Special.Value)
            {
                case SpecialType.SecondWind:
                    benefit += MissingDurabilityBenefit(decision.Self.Durability,
                        decision.Self.MaxDurability);
                    break;
                case SpecialType.Flow:
                case SpecialType.DeepBreath:
                    benefit += AIResourceEvaluation.EnergyGain(decision.Self.AvailableEnergy) / 2;
                    break;
                case SpecialType.Block:
                case SpecialType.Evade:
                case SpecialType.PerfectBlock:
                    var attack = decision.Reaction.Attack;
                    if (attack != null && attack.DefenderId == decision.PlayerId &&
                        attack.Card != null && attack.Card.PrintedDamage.HasValue)
                        reaction += Math.Max(0, Math.Min(40, attack.Card.PrintedDamage.Value));
                    break;
            }
            return new AIDecisionScore(baseline.BasePreference, baseline.Energy,
                benefit, reaction, baseline.Risk + risk);
        }
    }
}
