using System;

namespace StrikeKings.Core
{
    public sealed class AttackGameplayEventPayload
        : GameplayEventPayload
    {
        public long AttackSequenceId { get; }

        public int AttackIndex { get; }

        public string CardId { get; }

        public long CardInstanceId { get; }

        public int EffectiveAccuracy { get; }

        public int? DiceRoll { get; }

        public int EnergySpent { get; }

        public bool HasDiceRoll =>
            DiceRoll.HasValue;

        public AttackGameplayEventPayload(
            long attackSequenceId,
            int attackIndex,
            string cardId,
            long cardInstanceId,
            int effectiveAccuracy,
            int? diceRoll,
            int energySpent)
        {
            if (attackSequenceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attackSequenceId));
            }

            if (attackIndex < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attackIndex));
            }

            if (string.IsNullOrWhiteSpace(cardId))
            {
                throw new ArgumentException(
                    "Card ID is required.",
                    nameof(cardId));
            }

            if (cardInstanceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(cardInstanceId));
            }

            if (effectiveAccuracy < 0 ||
                effectiveAccuracy > 5)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(effectiveAccuracy));
            }

            if (diceRoll.HasValue &&
                (diceRoll.Value < 1 ||
                 diceRoll.Value > 6))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(diceRoll));
            }

            if (energySpent < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(energySpent));
            }

            AttackSequenceId = attackSequenceId;
            AttackIndex = attackIndex;

            CardId = cardId;
            CardInstanceId = cardInstanceId;

            EffectiveAccuracy = effectiveAccuracy;
            DiceRoll = diceRoll;
            EnergySpent = energySpent;
        }
    }
}