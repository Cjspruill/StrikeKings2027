using System;

namespace StrikeKings.Core
{
    public static partial class ModifierResolver
    {
        public static AttackEffectModifiers
            EvaluateAttackModifiers(
                EffectController effects,
                int turnNumber,
                int roundNumber)
        {
            ValidateContext(
                effects,
                turnNumber,
                roundNumber);

            EffectInstance special =
                GetApplicableEffect(
                    effects.ActiveSpecial,
                    turnNumber,
                    roundNumber);

            EffectInstance finisher =
                GetApplicableEffect(
                    effects.ActiveFinisher,
                    turnNumber,
                    roundNumber);

            int energyCostModifier = 0;
            int thresholdModifier = 0;
            int rollModifier = 0;
            int damageModifier = 0;

            bool halveDamage = false;
            bool burnOutActive = false;
            bool stunnedActive = false;

            EffectInstance rollBonusEffect = null;
            EffectInstance damageBonusEffect = null;
            EffectInstance staggerEffect = null;

            if (special != null)
            {
                switch (special.Special)
                {
                    case SpecialType.Flow:

                        energyCostModifier = -1;

                        break;

                    case SpecialType.BurnOut:

                        burnOutActive = true;

                        break;

                    case SpecialType.Calculate:

                    case SpecialType.SideStep:

                        if (special.HasRemainingSingleUse)
                        {
                            rollModifier = 1;
                            rollBonusEffect = special;
                        }

                        break;

                    case SpecialType.AdrenalineRush:

                        if (special.HasRemainingSingleUse)
                        {
                            damageModifier = 5;
                            damageBonusEffect = special;
                        }

                        break;

                    case SpecialType.FightOrFlight:

                        if (special.Choice ==
                                FightOrFlightChoice.Fight &&
                            special.HasRemainingSingleUse)
                        {
                            damageModifier = 5;
                            damageBonusEffect = special;
                        }

                        break;
                }
            }

            if (finisher != null)
            {
                switch (finisher.Finisher)
                {
                    case FinisherType.Rocked:

                        thresholdModifier = 1;

                        break;

                    case FinisherType.Stunned:

                        stunnedActive = true;

                        break;

                    case FinisherType.Staggered:

                        if (finisher.HasRemainingSingleUse)
                        {
                            halveDamage = true;
                            staggerEffect = finisher;
                        }

                        break;
                }
            }

            return new AttackEffectModifiers(
                energyCostModifier,
                thresholdModifier,
                rollModifier,
                damageModifier,
                halveDamage,
                burnOutActive,
                stunnedActive,
                rollBonusEffect,
                damageBonusEffect,
                staggerEffect);
        }

        private static void ValidateContext(
            EffectController effects,
            int turnNumber,
            int roundNumber)
        {
            if (effects == null)
            {
                throw new ArgumentNullException(
                    nameof(effects));
            }

            if (effects.IsDisposed)
            {
                throw new ObjectDisposedException(
                    nameof(EffectController));
            }

            if (turnNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            if (roundNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(roundNumber));
            }
        }

        private static EffectInstance GetApplicableEffect(
            EffectInstance effect,
            int turnNumber,
            int roundNumber)
        {
            if (effect == null ||
                !effect.IsActive ||
                !effect.BoundTurnNumber.HasValue ||
                effect.BoundTurnNumber != turnNumber ||
                roundNumber < effect.ActivationRoundNumber)
            {
                return null;
            }

            if (turnNumber == effect.ActivationTurnNumber &&
                roundNumber != effect.ActivationRoundNumber)
            {
                return null;
            }

            return effect;
        }
    }
}