using System;

namespace StrikeKings.Core
{
    internal sealed class PlayerDecisionEffect
    {
        internal SpecialType Special { get; }
        internal FinisherType Finisher { get; }
        internal FightOrFlightChoice Choice { get; }
        internal EffectLifetime Lifetime { get; }
        internal int ActivationTurnNumber { get; }
        internal int ActivationRoundNumber { get; }
        internal bool IsActive { get; }
        internal int? BoundTurnNumber { get; }
        internal bool HasRemainingSingleUse { get; }

        internal PlayerDecisionEffect(EffectInstance effect)
        {
            if (effect == null)
                throw new ArgumentNullException(nameof(effect));

            Special = effect.Special;
            Finisher = effect.Finisher;
            Choice = effect.Choice;
            Lifetime = effect.Lifetime;
            ActivationTurnNumber = effect.ActivationTurnNumber;
            ActivationRoundNumber = effect.ActivationRoundNumber;
            IsActive = effect.IsActive;
            BoundTurnNumber = effect.BoundTurnNumber;
            HasRemainingSingleUse = effect.HasRemainingSingleUse;
        }
    }

    // Public, observable state only. Counts are intentionally not
    // accompanied by identities or ordering of either draw pile or
    // the opponent's hand/discard/committed-but-unrevealed cards.
    internal sealed class PlayerDecisionPublicState
    {
        internal int PlayerId { get; }
        internal string FighterId { get; }
        internal string FighterName { get; }
        internal FighterType FighterType { get; }
        internal FighterAbilityType AbilityType { get; }
        internal int Durability { get; }
        internal int MaxDurability { get; }
        internal int AvailableEnergy { get; }
        internal int HandCount { get; }
        internal int DeckCount { get; }
        internal int DiscardCount { get; }
        internal PlayerDecisionEffect ActiveSpecial { get; }
        internal PlayerDecisionEffect ActiveFinisher { get; }

        internal PlayerDecisionPublicState(PlayerState player)
        {
            if (player == null)
                throw new ArgumentNullException(nameof(player));

            PlayerId = player.PlayerId;
            FighterId = player.Fighter.FighterId;
            FighterName = player.Fighter.Definition.DisplayName;
            FighterType = player.Fighter.FighterType;
            AbilityType = player.Fighter.AbilityType;
            Durability = player.Durability.CurrentDurability;
            MaxDurability = player.Durability.MaxDurability;
            AvailableEnergy = player.Energy.AvailableEnergy;
            HandCount = player.HandCount;
            DeckCount = player.DeckCount;
            DiscardCount = player.DiscardCount;

            var special = player.Effects.ActiveSpecial;
            var finisher = player.Effects.ActiveFinisher;
            ActiveSpecial = special == null ? null : new PlayerDecisionEffect(special);
            ActiveFinisher = finisher == null ? null : new PlayerDecisionEffect(finisher);
        }
    }
}
