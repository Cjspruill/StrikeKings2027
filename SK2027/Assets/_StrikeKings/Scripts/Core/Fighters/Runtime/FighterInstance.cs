using System;

namespace StrikeKings.Core
{
    public sealed class FighterInstance
    {
        public int OwnerId { get; }

        public FighterData Definition { get; }

        public string FighterId =>
            Definition.FighterId;

        public FighterType FighterType =>
            Definition.FighterType;

        public FighterAbilityType AbilityType =>
            Definition.AbilityType;

        public int StartingDurability =>
            Definition.StartingDurability;

        public int MaxDurability =>
            Definition.MaxDurability;

        public int AttackAbilityUses { get; private set; }

        public int TurnAbilityUses { get; private set; }

        public int RoundAbilityUses { get; private set; }

        public int MatchAbilityUses { get; private set; }

        public FighterInstance(
            int ownerId,
            FighterData definition)
        {
            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            if (definition == null)
            {
                throw new ArgumentNullException(
                    nameof(definition));
            }

            OwnerId = ownerId;
            Definition = definition;
        }

        public int GetAbilityUsage(AbilityUsageScope scope)
        {
            return scope switch
            {
                AbilityUsageScope.None => 0,
                AbilityUsageScope.PerAttack => AttackAbilityUses,
                AbilityUsageScope.PerTurn => TurnAbilityUses,
                AbilityUsageScope.PerRound => RoundAbilityUses,
                AbilityUsageScope.PerMatch => MatchAbilityUses,

                _ => throw new ArgumentOutOfRangeException(
                    nameof(scope))
            };
        }

        public bool HasRemainingUses(
            AbilityUsageScope scope,
            int maximumUses)
        {
            if (scope == AbilityUsageScope.None)
                return true;

            if (maximumUses < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maximumUses));
            }

            return GetAbilityUsage(scope) < maximumUses;
        }

        internal void RecordAbilityUse()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            AttackAbilityUses++;
            TurnAbilityUses++;
            RoundAbilityUses++;
            MatchAbilityUses++;
        }

        internal void ResetAttackUsage()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            AttackAbilityUses = 0;
        }

        internal void ResetTurnUsage()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            TurnAbilityUses = 0;
        }

        internal void ResetRoundUsage()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            RoundAbilityUses = 0;
        }

        internal void ResetMatchUsage()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            AttackAbilityUses = 0;
            TurnAbilityUses = 0;
            RoundAbilityUses = 0;
            MatchAbilityUses = 0;
        }
    }
}
