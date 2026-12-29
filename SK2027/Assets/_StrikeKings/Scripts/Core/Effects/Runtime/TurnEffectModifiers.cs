namespace StrikeKings.Core
{
    public readonly struct TurnEffectModifiers
    {
        public bool IsOwnerTurn { get; }

        public int BaseEnergyPlacementAllowance { get; }

        public int EnergyPlacementBonus { get; }

        public int EffectiveEnergyPlacementAllowance =>
            BaseEnergyPlacementAllowance +
            EnergyPlacementBonus;

        public bool EnergyPlacementPrevented =>
            EffectiveEnergyPlacementAllowance == 0;

        public bool RegularSpecialsPrevented { get; }

        internal TurnEffectModifiers(
            bool isOwnerTurn,
            int baseEnergyPlacementAllowance,
            int energyPlacementBonus,
            bool regularSpecialsPrevented)
        {
            IsOwnerTurn = isOwnerTurn;

            BaseEnergyPlacementAllowance =
                baseEnergyPlacementAllowance;

            EnergyPlacementBonus =
                energyPlacementBonus;

            RegularSpecialsPrevented =
                regularSpecialsPrevented;
        }
    }
}