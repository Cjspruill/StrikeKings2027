namespace StrikeKings.Core
{
    public sealed partial class TurnManager
    {
        private void BindCurrentTurnPlacementModifiers(
            PlayerState player)
        {
            if (LifetimeEffects == null)
                return;

            int turnNumber = Match.TurnNumber;
            int roundNumber = Match.RoundNumber;

            player.Energy.SetTurnPlacementAllowanceEvaluator(
                () =>
                {
                    if (!Match.IsActive ||
                        Match.ActivePlayerId != player.PlayerId ||
                        Match.TurnNumber != turnNumber ||
                        Match.RoundNumber != roundNumber ||
                        player.IsDisposed ||
                        !player.IsActive ||
                        player.Effects.IsDisposed)
                    {
                        return null;
                    }

                    var modifiers =
                        ModifierResolver.EvaluateTurnModifiers(
                            player.Effects,
                            player.PlayerId,
                            turnNumber,
                            roundNumber);

                    if (modifiers.EnergyPlacementPrevented ||
                        modifiers.BaseEnergyPlacementAllowance !=
                            EnergySystem.BasePlacementAllowance ||
                        modifiers.EnergyPlacementBonus != 0)
                    {
                        return modifiers
                            .EffectiveEnergyPlacementAllowance;
                    }

                    return null;
                });
        }
    }
}