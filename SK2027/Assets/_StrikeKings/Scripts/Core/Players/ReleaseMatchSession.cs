using System;

namespace StrikeKings.Core
{
    // Trusted main-thread composition. A session owns one initialized match,
    // its human input router and the decision host. No new gameplay authority.
    internal sealed class ReleaseMatchSession : IDisposable
    {
        internal MatchController Controller { get; }
        internal LocalInputRouter Router { get; }
        internal MatchDecisionHost Host { get; }
        internal bool IsDisposed => Controller.IsDisposed;

        private ReleaseMatchSession(MatchController controller, LocalInputRouter router)
        {
            Controller = controller;
            Router = router;
            Host = new MatchDecisionHost(controller, router);
        }

        internal static ReleaseMatchSession StartPlayerVsAI(ReleaseMatchContent content,
            MatchInputScheme scheme, AIDifficulty difficulty, int seed,
            string firstFighterId, string secondFighterId, int humanSeat,
            LocalInputDevice humanDevice,
            float reactionClaimDurationSeconds = MatchSettings.DefaultReactionClaimDurationSeconds,
            Action<MatchController> beforeInitialize = null)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            if (humanSeat != 0 && humanSeat != 1)
                throw new ArgumentOutOfRangeException(nameof(humanSeat));
            if (!LocalInputRouter.IsValidHumanAssignment(scheme, humanDevice))
                throw new ArgumentException("Device does not match the PvE input scheme.", nameof(humanDevice));
            return Start(content, MatchMode.PlayerVsAI, scheme, difficulty, seed,
                firstFighterId, secondFighterId, reactionClaimDurationSeconds, beforeInitialize,
                controller => new LocalInputRouter(controller,
                    humanSeat == 0 ? controller.PlayerOne.PlayerId : controller.PlayerTwo.PlayerId,
                    humanDevice));
        }

        internal static ReleaseMatchSession StartLocal(ReleaseMatchContent content,
            MatchInputScheme scheme, int seed, string firstFighterId, string secondFighterId,
            LocalInputDevice firstDevice, LocalInputDevice secondDevice,
            float reactionClaimDurationSeconds = MatchSettings.DefaultReactionClaimDurationSeconds,
            Action<MatchController> beforeInitialize = null)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            if (!LocalInputRouter.IsValidAssignment(scheme, firstDevice, secondDevice))
                throw new ArgumentException("Device pairings do not match the local input scheme.");
            return Start(content, MatchMode.LocalPlayerVsPlayer, scheme, AIDifficulty.None, seed,
                firstFighterId, secondFighterId, reactionClaimDurationSeconds, beforeInitialize,
                controller => new LocalInputRouter(controller, firstDevice, secondDevice));
        }

        private static ReleaseMatchSession Start(ReleaseMatchContent content, MatchMode mode,
            MatchInputScheme scheme, AIDifficulty difficulty, int seed, string firstFighterId,
            string secondFighterId, float reactionClaimDurationSeconds,
            Action<MatchController> beforeInitialize, Func<MatchController, LocalInputRouter> createRouter)
        {
            var controller = content.CreateController(mode, scheme, difficulty,
                seed, firstFighterId, secondFighterId, reactionClaimDurationSeconds);
            try
            {
                // Trusted optional composition hook: observers attach before the first committed event.
                beforeInitialize?.Invoke(controller);
                var initialization = controller.InitializeMatch();
                if (!initialization.Success)
                    throw new InvalidOperationException("Unable to initialize release match: " +
                        initialization.Outcome + ": " + initialization.ErrorMessage);
                var router = createRouter(controller);
                return new ReleaseMatchSession(controller, router);
            }
            catch
            {
                controller.Dispose();
                throw;
            }
        }

        internal MatchDecisionHostResult Tick(double trustedNowSeconds)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(ReleaseMatchSession));
            return Host.Tick(trustedNowSeconds);
        }

        public void Dispose()
        {
            // Do not force teardown during a committed operation. If the
            // controller rejects disposal, the session remains available for recovery.
            Controller.Dispose();
            Router.ClearDecision();
        }
    }
}
