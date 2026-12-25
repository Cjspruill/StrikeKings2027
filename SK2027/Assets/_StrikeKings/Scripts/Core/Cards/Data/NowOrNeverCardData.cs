using UnityEngine;

namespace StrikeKings.Core
{
    [CreateAssetMenu(
        fileName = "NewNowOrNeverCard",
        menuName = "Strike Kings/Cards/Now or Never")]
    public sealed class NowOrNeverCardData : CardData
    {
        public override CardType CardType =>
            CardType.NowOrNever;

        public int MinimumEnergy => 2;

        public bool ConsumesAllEnergy => true;
    }
}