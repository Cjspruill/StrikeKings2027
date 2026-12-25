namespace StrikeKings.Core
{
    public readonly struct CardZoneChange
    {
        public CardInstance Card { get; }

        public CardZone PreviousZone { get; }

        public CardZone CurrentZone { get; }

        public CardZoneChange(
            CardInstance card,
            CardZone previousZone,
            CardZone currentZone)
        {
            Card = card;
            PreviousZone = previousZone;
            CurrentZone = currentZone;
        }
    }
}