namespace StrikeKings.Core
{
    public sealed partial class AttackValidator
    {
        public AttackValidationResult ValidateDeclaration(
            int attackerId,
            int defenderId,
            AttackSequenceSelection sequence,
            int effectCostModifier = 0,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            AttackValidationResult tierResult =
                ValidateTierEligibility(
                    attackerId,
                    defenderId,
                    sequence,
                    burnOutActive,
                    stunnedActive);

            if (!tierResult.IsValid)
                return tierResult;

            PlayerState attacker = Match.GetPlayer(attackerId);

            var baseCosts = new int[sequence.Count];

            for (int i = 0; i < sequence.Count; i++)
            {
                var card = Match.ZoneManager.GetCard(
                    sequence.Selections[i].CardInstanceId);
                baseCosts[i] = ((AttackCardData)card.Definition).EnergyCost;
            }

            var budget = AttackSequenceEnergyEvaluator.Evaluate(
                baseCosts,
                attacker.Energy.AvailableEnergy,
                attacker.AbilityResolver.GetOrdinaryAttackEnergyCostModifier(),
                effectCostModifier);

            if (!budget.CanAfford)
            {
                int rejectedIndex = budget.FirstUnaffordableIndex.Value;
                return new AttackValidationResult(
                    rejectedIndex == 0
                        ? AttackValidationOutcome.InsufficientInitialEnergy
                        : AttackValidationOutcome.InsufficientSequenceEnergy,
                    attackerId,
                    defenderId,
                    tierResult.TurnNumber,
                    tierResult.RoundNumber,
                    rejectedSelectionIndex: rejectedIndex,
                    rejectedCardInstanceId: sequence.Selections[rejectedIndex].CardInstanceId,
                    initialCost: budget.InitialCost,
                    sequenceEnergy: budget);
            }

            return new AttackValidationResult(
                AttackValidationOutcome.Valid,
                attackerId,
                defenderId,
                tierResult.TurnNumber,
                tierResult.RoundNumber,
                initialCost: budget.InitialCost,
                sequenceEnergy: budget);
        }
    }
}
