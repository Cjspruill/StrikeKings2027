namespace StrikeKings.Core
{
    public readonly struct CardRegistrationRequest
    {
        public CardInstance Card { get; }

        public CardZone InitialZone { get; }

        public CardRegistrationRequest(
            CardInstance card,
            CardZone initialZone)
        {
            Card = card;
            InitialZone = initialZone;
        }
    }
}