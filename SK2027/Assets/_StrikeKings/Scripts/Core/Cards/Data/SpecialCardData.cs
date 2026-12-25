using UnityEngine;

namespace StrikeKings.Core
{
    [CreateAssetMenu(
        fileName = "NewSpecialCard",
        menuName = "Strike Kings/Cards/Special")]
    public sealed class SpecialCardData : CardData
    {
        [Header("Special Definition")]
        [SerializeField] private SpecialType specialType;

        [Header("Activation")]
        [SerializeField] private SpecialTrigger triggers;

        [Header("Base Gameplay Values")]
        [SerializeField, Min(0)] private int energyCost;

        public override CardType CardType =>
            CardType.Special;

        public SpecialType SpecialType => specialType;

        public SpecialTrigger Triggers => triggers;

        public int EnergyCost => energyCost;

        public bool HasEnergyCost => energyCost > 0;

        public bool SupportsTrigger(SpecialTrigger trigger)
        {
            if (trigger == SpecialTrigger.None)
                return false;

            return (triggers & trigger) == trigger;
        }
    }
}