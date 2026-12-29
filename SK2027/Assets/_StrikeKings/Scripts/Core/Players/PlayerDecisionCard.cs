using System;

namespace StrikeKings.Core
{
    // Detached, immutable printed card values. No CardInstance,
    // ScriptableObject, artwork reference, or zone manager is retained.
    internal sealed class PlayerDecisionCard
    {
        internal int InstanceId { get; }
        internal int OwnerId { get; }
        internal string CardId { get; }
        internal string DisplayName { get; }
        internal string Description { get; }
        internal CardType CardType { get; }
        internal CardZone Zone { get; }

        internal int? PrintedEnergyCost { get; }
        internal int? PrintedAccuracy { get; }
        internal int? PrintedDamage { get; }
        internal AttackTier? EligibleTiers { get; }
        internal AttackClassification? Classification { get; }
        internal FinisherType? Finisher { get; }
        internal SpecialType? Special { get; }
        internal SpecialTrigger? Triggers { get; }

        internal PlayerDecisionCard(CardInstance card, CardZone zone)
        {
            if (card == null)
                throw new ArgumentNullException(nameof(card));

            InstanceId = card.InstanceId;
            OwnerId = card.OwnerId;
            CardId = card.CardId;
            DisplayName = card.Definition.DisplayName;
            Description = card.Definition.Description;
            CardType = card.CardType;
            Zone = zone;

            if (card.Definition is AttackCardData attack)
            {
                PrintedEnergyCost = attack.EnergyCost;
                PrintedAccuracy = attack.Accuracy;
                PrintedDamage = attack.Damage;
                EligibleTiers = attack.EligibleTiers;
                Classification = attack.Classification;
                Finisher = attack.FinisherType;
            }
            else if (card.Definition is SpecialCardData special)
            {
                PrintedEnergyCost = special.EnergyCost;
                Special = special.SpecialType;
                Triggers = special.Triggers;
            }
        }
    }
}
