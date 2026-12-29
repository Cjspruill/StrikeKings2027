using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // Detached inputs only. No match, effect controller, dice, or command execution.
    internal readonly struct AIAttackProjectionCard
    {
        internal readonly int Accuracy, Damage, Cost;
        internal readonly AttackTier Tier;
        internal readonly bool IsKick, Substitution;

        internal AIAttackProjectionCard(int accuracy, int damage, int cost,
            AttackTier tier, bool isKick = false, bool substitution = false)
        {
            if (accuracy < 0 || accuracy > 5) throw new ArgumentOutOfRangeException(nameof(accuracy));
            if (damage < 0) throw new ArgumentOutOfRangeException(nameof(damage));
            if (cost < 0) throw new ArgumentOutOfRangeException(nameof(cost));
            Accuracy = accuracy;
            Damage = damage;
            Cost = cost;
            Tier = tier;
            IsKick = isKick;
            Substitution = substitution;
        }
    }

    internal readonly struct AIAttackModifierProfile
    {
        internal readonly FighterAbilityType Ability;
        internal readonly SpecialType Special;
        internal readonly FinisherType Finisher;
        internal readonly FightOrFlightChoice Choice;
        internal readonly bool SpecialUse, FinisherUse;

        internal AIAttackModifierProfile(FighterAbilityType ability,
            SpecialType special = default, FinisherType finisher = default,
            FightOrFlightChoice choice = default, bool specialUse = false,
            bool finisherUse = false)
        {
            Ability = ability;
            Special = special;
            Finisher = finisher;
            Choice = choice;
            SpecialUse = specialUse;
            FinisherUse = finisherUse;
        }

        internal bool Titan => Ability == FighterAbilityType.IncreasedDamageAndCost;
        internal bool PreserveOnMiss => Ability == FighterAbilityType.PreserveEnergyOnMiss;
        internal bool BurnOut => Special == SpecialType.BurnOut;
        internal bool Stunned => Finisher == FinisherType.Stunned;
        internal bool RollBonus => SpecialUse &&
            (Special == SpecialType.Calculate || Special == SpecialType.SideStep);
        internal bool DamageBonus => SpecialUse &&
            (Special == SpecialType.AdrenalineRush ||
             (Special == SpecialType.FightOrFlight && Choice == FightOrFlightChoice.Fight));
        internal bool Stagger => FinisherUse && Finisher == FinisherType.Staggered;

        // Mirrors ModifierResolver.GetApplicableEffect against frozen values.
        internal static bool IsApplicable(PlayerDecisionEffect effect, int turn, int round)
        {
            return effect != null && effect.IsActive &&
                effect.BoundTurnNumber == turn &&
                round >= effect.ActivationRoundNumber &&
                (turn != effect.ActivationTurnNumber || round == effect.ActivationRoundNumber);
        }

        internal static AIAttackModifierProfile From(PlayerDecisionSnapshot decision)
        {
            var special = decision.Self.ActiveSpecial;
            var finisher = decision.Self.ActiveFinisher;
            if (!IsApplicable(special, decision.Context.TurnNumber, decision.Context.RoundNumber))
                special = null;
            if (!IsApplicable(finisher, decision.Context.TurnNumber, decision.Context.RoundNumber))
                finisher = null;
            return new AIAttackModifierProfile(decision.Self.AbilityType,
                special?.Special ?? default, finisher?.Finisher ?? default,
                special?.Choice ?? default, special?.HasRemainingSingleUse ?? false,
                finisher?.HasRemainingSingleUse ?? false);
        }
    }

    internal readonly struct AIAttackProjection
    {
        internal decimal ExpectedDamage { get; }
        internal decimal ExpectedEnergySpent { get; }
        internal decimal ExpectedAttempts { get; }
        internal decimal CompletionProbability { get; }

        internal AIAttackProjection(decimal damage, decimal energy, decimal attempts, decimal completion)
        {
            ExpectedDamage = damage;
            ExpectedEnergySpent = energy;
            ExpectedAttempts = attempts;
            CompletionProbability = completion;
        }
    }

    internal static class AIAttackModifierProjection
    {
        // Compatibility API: existing callers still receive full-sequence
        // pre-defense projections backed by the same isolated simulator.
        internal static AIAttackProjection Evaluate(IReadOnlyList<AIAttackProjectionCard> cards,
            int availableEnergy, AIAttackModifierProfile modifiers)
        {
            return AIAttackSimulation.Evaluate(cards, availableEnergy, modifiers,
                AttackSequenceSelection.MaximumCardCount).Projection;
        }
    }
}
