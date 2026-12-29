using System;

namespace StrikeKings.Core
{
    public static partial class ModifierResolver
    {
        public static TurnEffectModifiers
            EvaluateTurnModifiers(
                EffectController effects,
                int activePlayerId,
                int turnNumber,
                int roundNumber)
        {
            ValidateContext(
                effects,
                turnNumber,
                roundNumber);

            if (activePlayerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(activePlayerId));
            }

            bool isOwnerTurn =
                effects.OwnerId == activePlayerId;

            int basePlacementAllowance =
                EnergySystem.BasePlacementAllowance;

            int placementBonus = 0;

            bool regularSpecialsPrevented = false;

            if (!isOwnerTurn)
            {
                return new TurnEffectModifiers(
                    false,
                    basePlacementAllowance,
                    placementBonus,
                    regularSpecialsPrevented);
            }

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

            if (finisher != null)
            {
                switch (finisher.Finisher)
                {
                    case FinisherType.Drained:

                        basePlacementAllowance = 1;

                        break;

                    case FinisherType.Paralyzed:

                        basePlacementAllowance = 0;

                        break;

                    case FinisherType.Confused:

                        regularSpecialsPrevented = true;

                        break;
                }
            }

            if (special != null &&
                special.Special ==
                    SpecialType.DeepBreath &&
                basePlacementAllowance > 0)
            {
                placementBonus = 1;
            }

            return new TurnEffectModifiers(
                isOwnerTurn,
                basePlacementAllowance,
                placementBonus,
                regularSpecialsPrevented);
        }
    }
}