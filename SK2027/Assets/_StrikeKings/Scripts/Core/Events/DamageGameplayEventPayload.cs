using System;

namespace StrikeKings.Core
{
    public sealed class DamageGameplayEventPayload
        : GameplayEventPayload
    {
        public long AttackSequenceId { get; }

        public int AttackIndex { get; }

        public string CardId { get; }

        public long CardInstanceId { get; }

        public int ResolvedDamage { get; }

        public int ActualDurabilityLost { get; }

        public DamageGameplayEventPayload(
            long attackSequenceId,
            int attackIndex,
            string cardId,
            long cardInstanceId,
            int resolvedDamage,
            int actualDurabilityLost)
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

            if (resolvedDamage < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(resolvedDamage));
            }

            if (actualDurabilityLost < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(actualDurabilityLost));
            }

            AttackSequenceId = attackSequenceId;
            AttackIndex = attackIndex;

            CardId = cardId;
            CardInstanceId = cardInstanceId;

            ResolvedDamage = resolvedDamage;
            ActualDurabilityLost = actualDurabilityLost;
        }
    }
}