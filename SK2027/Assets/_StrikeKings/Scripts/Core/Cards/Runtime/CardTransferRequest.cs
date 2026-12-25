namespace StrikeKings.Core
{
    public readonly struct CardTransferRequest
    {
        public int InstanceId { get; }

        public CardZone ExpectedSource { get; }

        public CardZone Destination { get; }

        public CardTransferRequest(
            int instanceId,
            CardZone expectedSource,
            CardZone destination)
        {
            InstanceId = instanceId;
            ExpectedSource = expectedSource;
            Destination = destination;
        }
    }
}