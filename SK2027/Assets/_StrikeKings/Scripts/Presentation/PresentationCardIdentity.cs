using System;

namespace StrikeKings.Presentation
{
    // A runtime card may change owners, zones or visibility without changing identity.
    // Catalog fighter cards and concealed placeholder cards are not runtime card IDs.
    public readonly struct PresentationCardIdentity : IEquatable<PresentationCardIdentity>
    {
        public Guid MatchId { get; }
        public int InstanceId { get; }

        public bool IsValid => MatchId != Guid.Empty && InstanceId > 0;

        public PresentationCardIdentity(Guid matchId, int instanceId)
        {
            if (matchId == Guid.Empty)
                throw new ArgumentException("A match identity is required.", nameof(matchId));
            if (instanceId <= 0)
                throw new ArgumentOutOfRangeException(nameof(instanceId));

            MatchId = matchId;
            InstanceId = instanceId;
        }

        public bool Equals(PresentationCardIdentity other) =>
            MatchId == other.MatchId && InstanceId == other.InstanceId;

        public override bool Equals(object obj) =>
            obj is PresentationCardIdentity other && Equals(other);

        public override int GetHashCode()
        {
            unchecked { return (MatchId.GetHashCode() * 397) ^ InstanceId; }
        }

        public static bool operator ==(PresentationCardIdentity left, PresentationCardIdentity right) =>
            left.Equals(right);

        public static bool operator !=(PresentationCardIdentity left, PresentationCardIdentity right) =>
            !left.Equals(right);
    }
}
