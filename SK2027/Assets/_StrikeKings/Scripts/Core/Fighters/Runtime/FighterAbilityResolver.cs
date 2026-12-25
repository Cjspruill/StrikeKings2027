using System;

namespace StrikeKings.Core
{
    public sealed class FighterAbilityResolver
    {
        private readonly FighterAbilityController controller;

        private bool isResolving;

        public FighterInstance Fighter =>
            controller.Fighter;

        public int OwnerId =>
            Fighter.OwnerId;

        public FighterAbilityType AbilityType =>
            controller.AbilityType;

        public bool IsResolving =>
            isResolving;

        public FighterAbilityResolver(
            FighterAbilityController controller)
        {
            this.controller = controller ??
                throw new ArgumentNullException(
                    nameof(controller));
        }

        private bool CanResolve(
     FighterAbilityType requiredAbility)
        {
            return !isResolving &&
                requiredAbility != FighterAbilityType.None &&
                AbilityType == requiredAbility &&
                controller.HasRemainingUses();
        }

        private bool TryResolve(
    FighterAbilityType requiredAbility,
    Func<bool> resolveAction)
        {
            if (resolveAction == null)
            {
                throw new ArgumentNullException(
                    nameof(resolveAction));
            }

            if (!CanResolve(requiredAbility))
                return false;

            if (!controller.IsOptional &&
                !controller.IsAutomatic)
            {
                return false;
            }

            isResolving = true;

            try
            {
                if (!resolveAction())
                    return false;

                return controller.TryRecordCommittedUse();
            }
            finally
            {
                isResolving = false;
            }
        }

        #region Passive Abilities

        public int GetBaseHandLimit()
        {
            return AbilityType ==
                FighterAbilityType.IncreasedHandLimit
                    ? 7
                    : 5;
        }

        public int GetOrdinaryAttackDamageModifier()
        {
            return AbilityType ==
                FighterAbilityType.IncreasedDamageAndCost
                    ? 5
                    : 0;
        }

        public int GetOrdinaryAttackEnergyCostModifier()
        {
            return AbilityType ==
                FighterAbilityType.IncreasedDamageAndCost
                    ? 1
                    : 0;
        }

        public int GetRegularSpecialAllowance()
        {
            return controller.GetRegularSpecialAllowance();
        }

        public int GetOrdinaryAttackAccuracyModifier(
            bool isKick)
        {
            return isKick &&
                AbilityType ==
                FighterAbilityType.IncreasedKickAccuracy
                    ? 1
                    : 0;
        }

        public bool PreservesEnergyOnOrdinaryAttackMiss()
        {
            return AbilityType ==
                FighterAbilityType.PreserveEnergyOnMiss;
        }

        #endregion

        #region Automatic and Optional Abilities

        // Bones

        public bool CanResolveAdditionalTurnDraw()
        {
            return CanResolve(
                FighterAbilityType.AdditionalTurnDraw);
        }

        internal bool TryResolveAdditionalTurnDraw(
            Func<bool> drawAdditionalCard)
        {
            return TryResolve(
                FighterAbilityType.AdditionalTurnDraw,
                drawAdditionalCard);
        }

        // Cyrus

        public bool CanResolveDiscardedEnergyRetrieval()
        {
            return CanResolve(
                FighterAbilityType.RetrieveDiscardedEnergy);
        }

        internal bool TryResolveDiscardedEnergyRetrieval(
            Func<bool> retrieveEnergyCard)
        {
            return TryResolve(
                FighterAbilityType.RetrieveDiscardedEnergy,
                retrieveEnergyCard);
        }

        // Creature

        public bool CanResolveAttackTierSubstitution()
        {
            return CanResolve(
                FighterAbilityType.AttackTierSubstitution);
        }

        internal bool TryResolveAttackTierSubstitution(
            Func<bool> commitSubstitution)
        {
            return TryResolve(
                FighterAbilityType.AttackTierSubstitution,
                commitSubstitution);
        }

        #endregion
    }
}