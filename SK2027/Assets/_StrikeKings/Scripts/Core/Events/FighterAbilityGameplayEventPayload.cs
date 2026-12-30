using System;

namespace StrikeKings.Core
{
    public sealed class FighterAbilityGameplayEventPayload
        : GameplayEventPayload
    {
        public string FighterId { get; }

        public string AbilityId { get; }

        public string SourceCardId { get; }

        public long? SourceCardInstanceId { get; }

        public bool HasSourceCard =>
            SourceCardInstanceId.HasValue;

        public FighterAbilityGameplayEventPayload(
            string fighterId,
            string abilityId,
            string sourceCardId = null,
            long? sourceCardInstanceId = null)
        {
            if (string.IsNullOrWhiteSpace(fighterId))
            {
                throw new ArgumentException(
                    "Fighter ID is required.",
                    nameof(fighterId));
            }

            if (string.IsNullOrWhiteSpace(abilityId))
            {
                throw new ArgumentException(
                    "Ability ID is required.",
                    nameof(abilityId));
            }

            if (sourceCardId != null &&
                string.IsNullOrWhiteSpace(sourceCardId))
            {
                throw new ArgumentException(
                    "Source card ID cannot be blank.",
                    nameof(sourceCardId));
            }

            if (sourceCardInstanceId.HasValue &&
                sourceCardInstanceId.Value <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sourceCardInstanceId));
            }

            if ((sourceCardId != null) !=
                sourceCardInstanceId.HasValue)
            {
                throw new ArgumentException(
                    "Source card identifiers must be " +
                    "provided together.");
            }

            FighterId = fighterId;
            AbilityId = abilityId;

            SourceCardId = sourceCardId;
            SourceCardInstanceId = sourceCardInstanceId;
        }
    }
}