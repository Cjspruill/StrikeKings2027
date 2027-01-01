using System;
using System.Linq;
using StrikeKings.Infrastructure;

namespace StrikeKings.Presentation
{
    // Pre-match setup only. Physical page turning and seat prompts are owned
    // by the later binder view. The front-end flow alone validates setup/launch.
    public sealed class PresentationFighterBinderInteraction
    {
        private readonly ReleaseFrontEndFlow flow;
        private readonly PresentationLifetime lifetime = new PresentationLifetime();
        private ReleaseFrontEndState setup;

        public PresentationFighterBinderInteraction(ReleaseFrontEndFlow flow)
        {
            this.flow = flow ?? throw new ArgumentNullException(nameof(flow));
        }

        // Rebind on page/seat change so delayed clicks cannot select a new page.
        public PresentationLifetimeToken Bind(ReleaseFrontEndState expected)
        {
            if (expected == null || !ReferenceEquals(expected, flow.Current) ||
                expected.Screen != ReleaseFrontEndScreen.Setup) return null;
            Invalidate();
            setup = expected;
            return lifetime.Begin();
        }

        public bool IsCurrent(PresentationLifetimeToken expected)
            => lifetime.IsCurrent(expected) && setup != null &&
                ReferenceEquals(setup, flow.Current) && setup.Screen == ReleaseFrontEndScreen.Setup;

        public void Invalidate()
        {
            lifetime.Invalidate();
            setup = null;
        }

        // Explicit seat, exact catalog identity, no launch or navigation.
        // A successful configuration changes the flow state and revokes this binding.
        public bool TryChoose(PresentationLifetimeToken expected, int seatIndex, string fighterId)
        {
            if (!IsCurrent(expected) || (seatIndex != 0 && seatIndex != 1) ||
                string.IsNullOrWhiteSpace(fighterId) ||
                !flow.Fighters.Any(f => string.Equals(f.FighterId, fighterId, StringComparison.Ordinal)))
                return false;

            var candidate = seatIndex == 0 ? setup.Setup.With(playerOneFighterId: fighterId)
                : setup.Setup.With(playerTwoFighterId: fighterId);
            if (!flow.TryConfigure(setup, candidate)) return false;
            Invalidate();
            return true;
        }
    }
}
