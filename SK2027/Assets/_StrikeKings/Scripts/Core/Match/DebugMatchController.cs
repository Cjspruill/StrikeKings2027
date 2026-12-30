using System;

namespace StrikeKings.Core
{
    // S05 composition root. This is a distinct, Editor-only controlled
    // experiment, not an alternate gameplay rules engine or player mode.
    // Attach an observer before InitializeMatch; enroll it before Tick.
    public sealed class DebugMatchController : IDisposable
    {
        public MatchController Controller { get; }
        public DevelopmentMatchScenario Scenario { get; }
        internal MatchDecisionHost Host { get; private set; }

        private DebugMatchController(MatchController controller, DevelopmentMatchScenario scenario)
        {
            Controller = controller;
            Scenario = scenario;
        }

        public static DebugMatchController Create(MatchSettings settings, DevelopmentMatchScenario scenario)
        {
#if UNITY_EDITOR
            GameplayObserverMutationGuard.ThrowIfActive();
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (scenario == null) throw new ArgumentNullException(nameof(scenario));
            if (!settings.IsPlayerVsAI)
                throw new ArgumentException("Controlled scenarios require the development AI-versus-AI composition.", nameof(settings));

            var controller = MatchController.CreateDevelopmentBatch(settings);
            try
            {
                controller.ConfigureDevelopmentScenario(scenario);
                return new DebugMatchController(controller, scenario);
            }
            catch
            {
                controller.Dispose();
                throw;
            }
#else
            throw new PlatformNotSupportedException("Controlled scenarios are available only in the Unity Editor.");
#endif
        }

        public MatchInitializationResult InitializeMatch()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            var result = Controller.InitializeMatch();
            if (result.Success)
                Host = MatchDecisionHost.CreateDevelopmentBatch(Controller);
            return result;
        }

        // One normal host operation, with a caller-supplied trusted clock.
        // The caller may stop at CanAbortMatch; never force resolution locks.
        public bool Tick(double trustedNowSeconds)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (Host == null || Controller.IsDisposed || !Controller.IsActive)
                return false;
            long before = Controller.GameplayEventCount;
            var result = Host.Tick(trustedNowSeconds);
            return Controller.GameplayEventCount != before ||
                (result.Outcome == MatchDecisionHostOutcome.AutomaticStep && result.Automatic.MadeProgress) ||
                (result.CommandResult != null && (result.CommandResult.Success ||
                    result.CommandResult.WasCommitted || result.CommandResult.WasFinalized));
        }

        public void Dispose()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            Controller.Dispose();
            Host = null;
        }
    }
}
