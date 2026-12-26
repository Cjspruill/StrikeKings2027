namespace StrikeKings.Core
{
    public static class AttackCostAuthorizationEvaluator
    {
        public static AttackCostAuthorization Evaluate(
            AttackEnergyCostEvaluation cost,
            bool attackerActive,
            bool preservesEnergyOnMiss = false)
        {
            AttackCostAuthorizationOutcome outcome;

            if (!attackerActive)
            {
                outcome =
                    AttackCostAuthorizationOutcome.AttackerInactive;
            }
            else if (!cost.CanAfford)
            {
                outcome =
                    AttackCostAuthorizationOutcome.InsufficientEnergy;
            }
            else if (preservesEnergyOnMiss)
            {
                outcome =
                    AttackCostAuthorizationOutcome.AuthorizedDeferred;
            }
            else
            {
                outcome =
                    AttackCostAuthorizationOutcome.AuthorizedBeforeAccuracy;
            }

            return new AttackCostAuthorization(
                cost,
                outcome,
                preservesEnergyOnMiss);
        }

        public static AttackDeferredCostEvaluation EvaluateDeferredPayment(
            AttackCostAuthorization authorization,
            AttackContactType contactType)
        {
            AttackDeferredCostOutcome outcome;

            if (!authorization.IsAuthorized)
            {
                outcome = AttackDeferredCostOutcome.NotAuthorized;
            }
            else if (!authorization.RequiresDeferredPayment)
            {
                outcome = AttackDeferredCostOutcome.NotDeferred;
            }
            else
            {
                switch (contactType)
                {
                    case AttackContactType.Contact:
                    case AttackContactType.Blocked:
                        outcome = AttackDeferredCostOutcome.Spend;
                        break;

                    case AttackContactType.Miss:
                    case AttackContactType.ForcedMiss:
                        outcome = AttackDeferredCostOutcome.Preserve;
                        break;

                    default:
                        outcome =
                            AttackDeferredCostOutcome.InvalidContact;
                        break;
                }
            }

            return new AttackDeferredCostEvaluation(
                authorization,
                contactType,
                outcome);
        }
    }
}