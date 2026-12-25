using UnityEngine;

namespace StrikeKings.Core
{
    [CreateAssetMenu(
        fileName = "NewAttackCard",
        menuName = "Strike Kings/Cards/Attack")]
    public sealed class AttackCardData : CardData
    {
        [Header("Base Gameplay Values")]
        [SerializeField, Min(0)] private int energyCost;
        [SerializeField, Min(0)] private int accuracy;
        [SerializeField, Min(0)] private int damage;

        [Header("Attack Classification")]
        [SerializeField] private AttackTier eligibleTiers;
        [SerializeField] private AttackClassification classification;

        [Header("Finisher")]
        [SerializeField] private FinisherType finisherType;

        public override CardType CardType =>
            CardType.Attack;

        public int EnergyCost => energyCost;
        public int Accuracy => accuracy;
        public int Damage => damage;

        public AttackTier EligibleTiers => eligibleTiers;

        public AttackClassification Classification =>
            classification;

        public FinisherType FinisherType => finisherType;

        public bool IsKick =>
            classification == AttackClassification.Kick;

        public bool HasFinisher =>
            finisherType != FinisherType.None;

        public bool IsEligibleForTier(AttackTier tier)
        {
            if (tier != AttackTier.Tier1 &&
                tier != AttackTier.Tier2 &&
                tier != AttackTier.Tier3)
            {
                return false;
            }

            return (eligibleTiers & tier) == tier;
        }
    }
}