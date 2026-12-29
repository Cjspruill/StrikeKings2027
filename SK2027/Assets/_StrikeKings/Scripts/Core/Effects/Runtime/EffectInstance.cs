using System;

namespace StrikeKings.Core
{
    public sealed partial class EffectInstance
    {
        public int InstanceId { get; }

        public int SourcePlayerId { get; }

        public int OwnerId { get; }

        public EffectData Definition { get; }

        public EffectGroup Group { get; }

        public SpecialType Special { get; }

        public FinisherType Finisher { get; }

        public FightOrFlightChoice Choice { get; }

        public EffectLifetime Lifetime { get; }

        public int ActivationTurnNumber { get; }

        public int ActivationRoundNumber { get; }

        public bool IsSpecial =>
            Group == EffectGroup.Special;

        public bool IsFinisher =>
            Group == EffectGroup.Finisher;

        internal EffectInstance(
            int instanceId,
            int sourcePlayerId,
            int ownerId,
            EffectData definition,
            int activationTurnNumber,
            int activationRoundNumber)
        {
            if (instanceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(instanceId));
            }

            if (sourcePlayerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sourcePlayerId));
            }

            if (ownerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ownerId));
            }

            if (definition == null)
            {
                throw new ArgumentNullException(
                    nameof(definition));
            }

            if (!definition.IsValidDefinition)
            {
                throw new ArgumentException(
                    "The effect definition is invalid.",
                    nameof(definition));
            }

            if (definition.IsImmediate)
            {
                throw new ArgumentException(
                    "Immediate effects do not require " +
                    "persistent runtime instances.",
                    nameof(definition));
            }

            if (activationTurnNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(activationTurnNumber));
            }

            if (activationRoundNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(activationRoundNumber));
            }

            if (definition.Group == EffectGroup.Special &&
                sourcePlayerId != ownerId)
            {
                throw new ArgumentException(
                    "The Special effect must belong " +
                    "to the activating participant.",
                    nameof(ownerId));
            }

            if (definition.Group == EffectGroup.Finisher &&
                sourcePlayerId == ownerId)
            {
                throw new ArgumentException(
                    "The Finisher effect must belong " +
                    "to the opposing participant.",
                    nameof(ownerId));
            }

            InstanceId = instanceId;
            SourcePlayerId = sourcePlayerId;
            OwnerId = ownerId;

            Definition = definition;

            Group = definition.Group;
            Special = definition.Special;
            Finisher = definition.Finisher;
            Choice = definition.Choice;
            Lifetime = definition.Lifetime;

            ActivationTurnNumber =
                activationTurnNumber;

            ActivationRoundNumber =
                activationRoundNumber;
        }
    }
}