using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private DevelopmentMatchScenario developmentScenario;

        // Only a label crosses into ordinary analytics. The configured
        // card identities are not part of public match metadata or history.
        public string DevelopmentScenarioId => developmentScenario?.ScenarioId;

        internal void ConfigureDevelopmentScenario(DevelopmentMatchScenario scenario)
        {
#if UNITY_EDITOR
            GameplayObserverMutationGuard.ThrowIfActive();
            if (scenario == null) throw new ArgumentNullException(nameof(scenario));
            if (!IsDevelopmentComposition || developmentScenario != null || IsDisposed || IsInitializingMatch ||
                Status != MatchStatus.NotStarted || GameplayEventCount != 0 ||
                ZoneManager.RegisteredCardCount != 0 || !OwnsParticipants ||
                !RequiresScheduledReactions || !Settings.IsPlayerVsAI)
                throw new InvalidOperationException("A scenario can only be configured on a fresh owned development match.");
            developmentScenario = scenario;
#else
            throw new PlatformNotSupportedException("Controlled scenarios are available only in the Unity Editor.");
#endif
        }

        private bool TryApplyDevelopmentOpeningHands()
        {
            if (developmentScenario == null) return true;
#if UNITY_EDITOR
            // Both seats already have their own legal seeded decks. Move
            // the requested instances to the front, retaining the relative
            // order of every other card. No added RNG consumption.
            return PlayerOne.Cards.Deck.TryPrioritizeDevelopmentOpeningCards(this, developmentScenario.PlayerOneOpeningCards) &&
                PlayerTwo.Cards.Deck.TryPrioritizeDevelopmentOpeningCards(this, developmentScenario.PlayerTwoOpeningCards);
#else
            return false;
#endif
        }
    }
}
