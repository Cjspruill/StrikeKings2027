using UnityEngine;

namespace StrikeKings.Core
{
    [CreateAssetMenu(
        fileName = "NewEnergyCard",
        menuName = "Strike Kings/Cards/Energy")]
    public sealed class EnergyCardData : CardData
    {
        public override CardType CardType =>
            CardType.Energy;

        public int EnergyValue => 1;
    }
}