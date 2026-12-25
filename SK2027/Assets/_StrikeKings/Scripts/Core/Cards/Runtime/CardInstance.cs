using System;

namespace StrikeKings.Core
{
    public sealed class CardInstance
    {
        public int InstanceId { get; }

        public int OwnerId { get; }

        public CardData Definition { get; }

        public string CardId => Definition.CardId;

        public CardType CardType => Definition.CardType;

        public CardInstance(
            int instanceId,
            int ownerId,
            CardData definition)
        {
            if (instanceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(instanceId));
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

            InstanceId = instanceId;
            OwnerId = ownerId;
            Definition = definition;
        }
    }
}