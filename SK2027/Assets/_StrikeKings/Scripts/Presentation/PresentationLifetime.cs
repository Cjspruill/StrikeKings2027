using System;

namespace StrikeKings.Presentation
{
    // An opaque, immutable generation token for one visual binding.
    // A pre-match presentation (e.g. the binder) need not have a match ID.
    public sealed class PresentationLifetimeToken
    {
        public Guid? MatchId { get; }

        internal PresentationLifetimeToken(Guid? matchId)
        {
            MatchId = matchId;
        }
    }

    // Main-thread presentation-only lifecycle. This cannot start, stop, tick,
    // or authorize gameplay. Use one lifetime per independently bound view.
    public sealed class PresentationLifetime
    {
        public PresentationLifetimeToken Current { get; private set; }
        public bool IsActive => Current != null;

        // Every bind replaces the previous generation, even for the same match.
        public PresentationLifetimeToken Begin(Guid? matchId = null)
        {
            if (matchId.HasValue && matchId.Value == Guid.Empty)
                throw new ArgumentException("Use null for a pre-match binding.", nameof(matchId));

            Current = new PresentationLifetimeToken(matchId);
            return Current;
        }

        public bool IsCurrent(PresentationLifetimeToken expected) =>
            expected != null && ReferenceEquals(expected, Current);

        // A delayed callback cannot unbind a newer generation.
        public bool End(PresentationLifetimeToken expected)
        {
            if (!IsCurrent(expected)) return false;
            Current = null;
            return true;
        }

        // Unconditional owner-side invalidation for disable/destroy/rebinding.
        public void Invalidate() => Current = null;
    }
}
