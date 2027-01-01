namespace StrikeKings.Core
{
    public sealed partial class AttackValidator
    {
        public AttackValidationResult ValidateTierEligibility(
            int attackerId,
            int defenderId,
            AttackSequenceSelection sequence,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            AttackValidationResult selectionResult =
                ValidateCardSelections(
                    attackerId,
                    defenderId,
                    sequence);

            if (!selectionResult.IsValid)
                return selectionResult;

            PlayerState attacker = Match.GetPlayer(attackerId);

            AttackValidationResult Finish(
                AttackValidationOutcome outcome,
                int? rejectedIndex = null,
                int? rejectedCardId = null)
            {
                return new AttackValidationResult(
                    outcome,
                    attackerId,
                    defenderId,
                    selectionResult.TurnNumber,
                    selectionResult.RoundNumber,
                    rejectedIndex,
                    rejectedCardId);
            }

            for (int i = 0; i < sequence.Count; i++)
            {
                AttackSelection selection = sequence.Selections[i];

                int instanceId = selection.CardInstanceId;

                if (i > 0 && !AttackSequenceSelection.CanFollowTier(
                        sequence.Selections[i - 1].AssignedTier,
                        selection.AssignedTier))
                {
                    return Finish(
                        AttackValidationOutcome.DescendingAttackTier,
                        i,
                        instanceId);
                }

                CardInstance card =
                    Match.ZoneManager.GetCard(instanceId);

                var definition = (AttackCardData)card.Definition;

                bool printedTierEligible =
                    definition.IsEligibleForTier(
                        selection.AssignedTier);

                if (!selection.RequestsTierSubstitution)
                {
                    if (!printedTierEligible)
                    {
                        return Finish(
                            AttackValidationOutcome.IneligibleAttackTier,
                            i,
                            instanceId);
                    }

                    continue;
                }

                if (printedTierEligible)
                {
                    return Finish(
                        AttackValidationOutcome.UnnecessaryTierSubstitution,
                        i,
                        instanceId);
                }

                bool isFinalLink =
                    i > 0 &&
                    i == sequence.Count - 1;

                if (!isFinalLink)
                {
                    return Finish(
                        AttackValidationOutcome.InvalidSubstitutionPosition,
                        i,
                        instanceId);
                }

                if (!attacker.AbilityResolver
                    .CanResolveAttackTierSubstitution())
                {
                    return Finish(
                        AttackValidationOutcome.TierSubstitutionUnavailable,
                        i,
                        instanceId);
                }

                if (!CanPotentiallyCompleteChain(
                    sequence,
                    burnOutActive,
                    stunnedActive))
                {
                    return Finish(
                        AttackValidationOutcome.SubstitutionCannotCompleteChain,
                        i,
                        instanceId);
                }
            }

            return Finish(AttackValidationOutcome.Valid);
        }

        private static bool CanPotentiallyCompleteChain(
            AttackSequenceSelection sequence,
            bool burnOutActive,
            bool stunnedActive)
        {
            if (sequence.Count < 2 || stunnedActive)
                return false;

            if (burnOutActive)
                return true;

            for (int i = 1; i < sequence.Count; i++)
            {
                AttackTier previousTier =
                    sequence.Selections[i - 1].AssignedTier;

                AttackTier currentTier =
                    sequence.Selections[i].AssignedTier;

                if (!AttackLinkEvaluator.IsStandardTransition(
                    previousTier,
                    currentTier))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
