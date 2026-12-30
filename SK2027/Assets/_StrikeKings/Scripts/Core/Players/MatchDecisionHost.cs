using System;

namespace StrikeKings.Core
{
    internal enum MatchDecisionHostOutcome
    {
        None = 0,
        AutomaticStep,
        AwaitingHuman,
        AICommandSubmitted,
        AICommandUnavailable,
        DecisionUnavailable,
        RefreshRejected,
        Busy
    }

    // Trusted host diagnostics. No decision snapshot or live card object
    // returned; a human view must still be obtained through the router.
    internal readonly struct MatchDecisionHostResult
    {
        internal MatchDecisionHostOutcome Outcome { get; }
        internal AutomaticResolutionResult Automatic { get; }
        internal int? DecisionOwnerId { get; }
        internal CommandProcessingResult CommandResult { get; }

        internal MatchDecisionHostResult(MatchDecisionHostOutcome outcome,
            AutomaticResolutionResult automatic = default,
            int? decisionOwnerId = null,
            CommandProcessingResult commandResult = null)
        {
            Outcome = outcome;
            Automatic = automatic;
            DecisionOwnerId = decisionOwnerId;
            CommandResult = commandResult;
        }
    }

    // Match-scoped, main-thread orchestration. No additional rule authority.
    // One call may perform one automatic engine operation OR submit one AI
    // command, never both. Clock/decision preparation still belongs to P07.
    // There is no loop, automatic human choice, or physical input dependency.
    internal sealed class MatchDecisionHost
    {
        private readonly MatchController controller;
        private readonly CommandProcessor processor;
        private readonly LocalInputRouter router;
        private readonly AIPlayerController firstAI;
        private readonly AIPlayerController secondAI;
        private bool ticking;

        internal Guid MatchId => processor.MatchId;
        internal bool IsDevelopmentBatch { get; }
        internal int? HumanPlayerId => router?.HumanPlayerId;

        // Release-mode composition: PvP needs two humans and no AI; PvE
        // needs the exact human enrollment from the match's trusted router.
        internal MatchDecisionHost(MatchController controller, LocalInputRouter router)
            : this(controller, router, false)
        {
        }

        // Development-only seeded AI/AI composition on existing PvE rules.
        // No new release MatchMode, no input router, no automatic readiness
        // bypass, and no on-screen hand presentation.
        internal static MatchDecisionHost CreateDevelopmentBatch(MatchController controller)
        {
#if UNITY_EDITOR
            return new MatchDecisionHost(controller, null, true);
#else
            throw new PlatformNotSupportedException("Automated playtests are available only in the Unity Editor.");
#endif
        }

        private MatchDecisionHost(MatchController controller, LocalInputRouter router,
            bool developmentBatch)
        {
            this.controller = controller ?? throw new ArgumentNullException(nameof(controller));
            if (controller.IsDisposed || !controller.IsActive)
                throw new ArgumentException("An initialized active match is required.", nameof(controller));

            processor = controller.ParticipantCommands;
            IsDevelopmentBatch = developmentBatch;

            if (developmentBatch)
            {
                if (!controller.Settings.IsPlayerVsAI || router != null)
                    throw new ArgumentException("Development batch requires PvE match settings and no human input.");
                var profile = AIDifficultyProfile.GetDefault(controller.Settings.Difficulty);
                firstAI = new AIPlayerController(controller.PlayerOne.PlayerId, processor.MatchId, profile);
                secondAI = new AIPlayerController(controller.PlayerTwo.PlayerId, processor.MatchId, profile);
                return;
            }

            if (controller.DevelopmentScenarioId != null || controller.IsDevelopmentComposition)
                throw new ArgumentException("Development compositions require the development host.", nameof(controller));

            this.router = router ?? throw new ArgumentNullException(nameof(router));
            if (router.MatchId != processor.MatchId || router.Scheme != controller.Settings.InputScheme ||
                router.IsPlayerVsAI != controller.Settings.IsPlayerVsAI)
                throw new ArgumentException("Router belongs to another match or mode.", nameof(router));

            if (controller.Settings.IsPlayerVsAI)
            {
                int? human = router.HumanPlayerId;
                int one = controller.PlayerOne.PlayerId;
                int two = controller.PlayerTwo.PlayerId;
                if (!human.HasValue || (human.Value != one && human.Value != two))
                    throw new ArgumentException("Explicit human enrollment is required.", nameof(router));

                var profile = AIDifficultyProfile.GetDefault(controller.Settings.Difficulty);
                if (human.Value == one)
                    secondAI = new AIPlayerController(two, processor.MatchId, profile);
                else
                    firstAI = new AIPlayerController(one, processor.MatchId, profile);
            }
            // Local PvP intentionally leaves both AI fields null.
        }

        internal MatchDecisionHostResult Tick(double trustedNowSeconds)
        {
            if (ticking || processor.IsProcessing)
                return new MatchDecisionHostResult(MatchDecisionHostOutcome.Busy);

            ticking = true;
            try
            {
                // P07 handles clock, committed resolution, victory recovery
                // and terminal/busy/integrity outcomes. A step that opened
                // a new reaction must return before dispatching its choice.
                var automatic = processor.AdvanceAutomaticResolution(trustedNowSeconds);
                if (automatic.Operation != AutomaticResolutionOperation.None ||
                    (automatic.Outcome != AutomaticResolutionOutcome.AwaitingParticipantDecision &&
                     automatic.Outcome != AutomaticResolutionOutcome.AwaitingReaction))
                    return new MatchDecisionHostResult(MatchDecisionHostOutcome.AutomaticStep, automatic);

                // Refresh issues new own-turn opportunities and consumes
                // closure. Never infer authority from active turn alone.
                if (!processor.RefreshDecision(trustedNowSeconds))
                    return new MatchDecisionHostResult(MatchDecisionHostOutcome.RefreshRejected, automatic);

                int? owner = processor.DecisionOwnerId;
                if (!owner.HasValue)
                    return new MatchDecisionHostResult(MatchDecisionHostOutcome.DecisionUnavailable, automatic);

                AIPlayerController ai = null;
                if (firstAI != null && firstAI.PlayerId == owner.Value)
                    ai = firstAI;
                else if (secondAI != null && secondAI.PlayerId == owner.Value)
                    ai = secondAI;

                if (ai == null)
                {
                    // Never acquire a private human snapshot on the host's
                    // automatic path. Disconnect/readiness cannot promote AI.
                    if (!IsDevelopmentBatch &&
                        (router.HumanPlayerId == owner ||
                         (!router.IsPlayerVsAI &&
                          (owner == controller.PlayerOne.PlayerId || owner == controller.PlayerTwo.PlayerId))))
                        return new MatchDecisionHostResult(MatchDecisionHostOutcome.AwaitingHuman, automatic, owner);

                    return new MatchDecisionHostResult(MatchDecisionHostOutcome.DecisionUnavailable, automatic);
                }

                if (!processor.TryGetDecisionSnapshot(ai.PlayerId, out var snapshot))
                    return new MatchDecisionHostResult(MatchDecisionHostOutcome.DecisionUnavailable, automatic, owner);

                var command = ai.SelectCommand(snapshot);
                if (command == null)
                    return new MatchDecisionHostResult(MatchDecisionHostOutcome.AICommandUnavailable, automatic, owner);

                // Participant and time are independently assigned by host.
                // A command result may be rejected or pending; never retry
                // it inside this tick or substitute a fabricated action.
                var submitted = processor.Submit(ai.PlayerId, command, trustedNowSeconds);
                return new MatchDecisionHostResult(MatchDecisionHostOutcome.AICommandSubmitted,
                    automatic, owner, submitted);
            }
            finally
            {
                ticking = false;
            }
        }
    }
}

