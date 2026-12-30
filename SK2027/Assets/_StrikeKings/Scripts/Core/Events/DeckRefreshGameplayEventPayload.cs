using System;

namespace StrikeKings.Core
{
    public sealed class DeckRefreshGameplayEventPayload
        : GameplayEventPayload
    {
        public int CardsRecycled { get; }

        public int EnergySpent { get; }

        public int DurabilityLost { get; }

        public DeckRefreshGameplayEventPayload(
            int cardsRecycled,
            int energySpent,
            int durabilityLost)
        {
            if (cardsRecycled <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(cardsRecycled));
            }

            if (energySpent < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(energySpent));
            }

            if (durabilityLost < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(durabilityLost));
            }

            CardsRecycled = cardsRecycled;
            EnergySpent = energySpent;
            DurabilityLost = durabilityLost;
        }
    }
}