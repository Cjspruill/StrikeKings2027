using System;

namespace StrikeKings.Core
{
    public static partial class ModifierResolver
    {
        public static bool PreventsNewAttackTargeting(
            EffectController targetEffects,
            int turnNumber,
            int roundNumber)
        {
            ValidateContext(
                targetEffects,
                turnNumber,
                roundNumber);

            EffectInstance special =
                targetEffects.ActiveSpecial;

            return special != null &&
                   special.Special == SpecialType.Intimidate &&
                   special.ActivationRoundNumber ==
                       roundNumber &&
                   special.ActivationTurnNumber <=
                       turnNumber;
        }

        public static DefenseEffectModifiers
            EvaluateDefenseModifiers(
                EffectController defenderEffects,
                int turnNumber,
                int roundNumber,
                int sequenceId,
                int attemptIndex,
                bool accuracySucceeded,
                int? chainId = null)
        {
            ValidateContext(
                defenderEffects,
                turnNumber,
                roundNumber);

            if (sequenceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sequenceId));
            }

            if (attemptIndex < 0 ||
                attemptIndex >= 3)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attemptIndex));
            }

            if (chainId.HasValue &&
                chainId.Value <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(chainId));
            }

            if (!accuracySucceeded)
                return default;

            EffectInstance special =
                defenderEffects.ActiveSpecial;

            if (special == null)
                return default;

            if (special.Special == SpecialType.BiteDown)
            {
                bool authorized =
                    chainId.HasValue &&
                    special.MatchesProtectedChain(
                        defenderEffects.OwnerId,
                        turnNumber,
                        roundNumber,
                        sequenceId,
                        chainId.Value);

                return authorized
                    ? new DefenseEffectModifiers(
                        AttackDefenseReaction.None,
                        biteDownEffect: special)
                    : default;
            }

            if (!special.MatchesIncomingAttack(
                defenderEffects.OwnerId,
                turnNumber,
                roundNumber,
                sequenceId,
                attemptIndex))
            {
                return default;
            }

            AttackDefenseReaction reaction =
                special.Special switch
                {
                    SpecialType.Evade =>
                        AttackDefenseReaction.Evade,

                    SpecialType.Block =>
                        AttackDefenseReaction.Block,

                    SpecialType.PerfectBlock =>
                        AttackDefenseReaction.PerfectBlock,

                    SpecialType.SideStep =>
                        AttackDefenseReaction.SideStep,

                    _ => AttackDefenseReaction.None
                };

            return reaction != AttackDefenseReaction.None
                ? new DefenseEffectModifiers(
                    reaction,
                    defenseEffect: special)
                : default;
        }
    }
}