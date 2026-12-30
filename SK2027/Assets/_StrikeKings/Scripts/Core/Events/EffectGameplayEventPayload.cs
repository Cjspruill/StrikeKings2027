using System;

namespace StrikeKings.Core
{
    public sealed class EffectGameplayEventPayload
        : GameplayEventPayload
    {
        public string EffectId { get; }

        public long EffectInstanceId { get; }

        public string SourceCardId { get; }

        public long? SourceCardInstanceId { get; }

        public bool HasSourceCard =>
            SourceCardInstanceId.HasValue;

        public EffectGameplayEventPayload(
            string effectId,
            long effectInstanceId,
            string sourceCardId = null,
            long? sourceCardInstanceId = null)
        {
            if (string.IsNullOrWhiteSpace(effectId))
            {
                throw new ArgumentException(
                    "Effect ID is required.",
                    nameof(effectId));
            }

            if (effectInstanceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(effectInstanceId));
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

            EffectId = effectId;
            EffectInstanceId = effectInstanceId;

            SourceCardId = sourceCardId;
            SourceCardInstanceId = sourceCardInstanceId;
        }
    }
}