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

            AttackSelection firstSelection =
                sequence.Selections[0];

            CardInstance firstCard =
                Match.ZoneManager.GetCard(
                    firstSelection.CardInstanceId);

            var definition =
                (AttackCardData)firstCard.Definition;

            AttackEnergyCostEvaluation initialCost =
                AttackEnergyCostEvaluator.Evaluate(
                    definition.EnergyCost,
                    attacker.Energy.AvailableEnergy,
                    attacker.AbilityResolver
                        .GetOrdinaryAttackEnergyCostModifier(),
                    effectCostModifier);

            if (!initialCost.CanAfford)
            {
                return new AttackValidationResult(
                    AttackValidationOutcome.InsufficientInitialEnergy,
                    attackerId,
                    defenderId,
                    tierResult.TurnNumber,
                    tierResult.RoundNumber,
                    rejectedSelectionIndex: 0,
                    rejectedCardInstanceId: firstCard.InstanceId,
                    initialCost: initialCost);
            }

            return new AttackValidationResult(
                AttackValidationOutcome.Valid,
                attackerId,
                defenderId,
                tierResult.TurnNumber,
                tierResult.RoundNumber,
                initialCost: initialCost);
        }
    }
}