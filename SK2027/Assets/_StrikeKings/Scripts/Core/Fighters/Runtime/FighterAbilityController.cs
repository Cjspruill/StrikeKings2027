using System;

namespace StrikeKings.Core
{
    public sealed class FighterAbilityController
    {
        public FighterInstance Fighter { get; }

        public FighterAbilityType AbilityType =>
            Fighter.AbilityType;

        public FighterAbilityController(
            FighterInstance fighter)
        {
            Fighter = fighter ??
                throw new ArgumentNullException(
                    nameof(fighter));
        }

        public FighterAbilityActivation ActivationType =>
            AbilityType switch
            {
                FighterAbilityType.None =>
                    FighterAbilityActivation.None,

                FighterAbilityType.AdditionalTurnDraw =>
                    FighterAbilityActivation.Automatic,

                FighterAbilityType.RetrieveDiscardedEnergy =>
                    FighterAbilityActivation.Optional,

                FighterAbilityType.AttackTierSubstitution =>
                    FighterAbilityActivation.Optional,

                FighterAbilityType.IncreasedHandLimit or
                FighterAbilityType.IncreasedDamageAndCost or
                FighterAbilityType.AdditionalSpecialAllowance or
                FighterAbilityType.IncreasedKickAccuracy or
                FighterAbilityType.PreserveEnergyOnMiss =>
                    FighterAbilityActivation.Passive,

                _ => throw new InvalidOperationException(
                    $"Unsupported ability: {AbilityType}")
            };

        public AbilityUsageScope UsageScope =>
            AbilityType switch
            {
                FighterAbilityType.AdditionalTurnDraw or
                FighterAbilityType.RetrieveDiscardedEnergy or
                FighterAbilityType.AttackTierSubstitution =>
                    AbilityUsageScope.PerTurn,

                _ => AbilityUsageScope.None
            };

        public int MaximumUses =>
            ActivationType switch
            {
                FighterAbilityActivation.None => 0,

                FighterAbilityActivation.Passive =>
                    int.MaxValue,

                _ => 1
            };

        public bool IsPassive =>
            ActivationType ==
            FighterAbilityActivation.Passive;

        public bool IsAutomatic =>
            ActivationType ==
            FighterAbilityActivation.Automatic;

        public bool IsOptional =>
            ActivationType ==
            FighterAbilityActivation.Optional;

        public bool HasRemainingUses()
        {
            if (ActivationType ==
                FighterAbilityActivation.None)
            {
                return false;
            }

            return Fighter.HasRemainingUses(
                UsageScope,
                MaximumUses);
        }

        public int GetRemainingUses()
        {
            if (!HasRemainingUses())
                return 0;

            if (UsageScope == AbilityUsageScope.None)
                return int.MaxValue;

            return Math.Max(
                0,
                MaximumUses -
                Fighter.GetAbilityUsage(UsageScope));
        }

        public int GetRegularSpecialAllowance()
        {
            return AbilityType ==
                FighterAbilityType.AdditionalSpecialAllowance
                    ? 2
                    : 1;
        }

        internal bool TryRecordCommittedUse()
        {
            if (!IsOptional && !IsAutomatic)
                return false;

            if (!HasRemainingUses())
                return false;

            Fighter.RecordAbilityUse();

            return true;
        }

        internal void OnAttackStarted()
        {
            Fighter.ResetAttackUsage();
        }

        internal void OnOwnerTurnStarted()
        {
            Fighter.ResetTurnUsage();
        }

        internal void OnRoundStarted()
        {
            Fighter.ResetRoundUsage();
        }

        internal void OnMatchStarted()
        {
            Fighter.ResetMatchUsage();
        }
    }
}