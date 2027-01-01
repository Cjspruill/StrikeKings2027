using System.Linq;

namespace StrikeKings.Core
{
    internal sealed partial class CommandProcessor
    {
        private AuthoritativeTurnClock turnClock;
        private bool turnClockRequiresPassControl;
        private int passControlTurn;
        private int? passControlOwner;

        internal TurnClockSnapshot? TurnClock => turnClock?.Snapshot;

        // Explicit trusted activation: the release scene will enroll at
        // its first authoritative frame after pass-control integration.
        // No participant command, presentation poll or repeated enable
        // can initialize/reset the timer.
        internal bool TryEnableTurnClock(double nowSeconds, bool requiresPassControl = false)
        {
            if (turnClock != null || isProcessing || IsControllerBusy() ||
                GameplayObserverMutationGuard.IsActive || controller.IsDisposed ||
                controller.IsInitializingMatch || !controller.IsActive ||
                controller.ActivePlayer == null ||
                !controller.ReactionScheduling.TryObserveTimestamp(nowSeconds))
                return false;

            var candidate = new AuthoritativeTurnClock(MatchId);
            turnClockRequiresPassControl = requiresPassControl;
            if (!candidate.TryObserve(MatchId, controller.TurnNumber,
                controller.ActivePlayer.PlayerId, nowSeconds, ReadTurnClockPauseReasons()))
            {
                turnClockRequiresPassControl = false;
                return false;
            }

            turnClock = candidate;
            return true;
        }

        // Called by the scene before synchronizing or forwarding queued input.
        // This samples time only; automatic progression remains a host tick.
        internal bool TryObserveSceneTurnClock(double nowSeconds) =>
            turnClock != null && !isProcessing && !IsControllerBusy() &&
            !controller.IsDisposed && controller.IsActive &&
            !controller.IsInitializingMatch && TrySampleTurnClock(nowSeconds);

        internal bool IsPassControlAcknowledged(int turn, int owner) =>
            turnClockRequiresPassControl && passControlTurn == turn &&
            passControlOwner == owner;

        // The exact projected decision is checked by the scene host.
        // The participant identity must additionally be the current authority.
        // Null revokes acknowledgement (cover, handoff or enrollment change).
        internal bool TrySetPassControlAcknowledgement(int turn, int? owner, double nowSeconds)
        {
            if (!turnClockRequiresPassControl || turnClock == null ||
                isProcessing || IsControllerBusy() || !IsMatchAvailable() ||
                turn != controller.TurnNumber ||
                (owner.HasValue && DecisionOwnerId != owner))
                return false;

            if (!TrySampleTurnClock(nowSeconds))
                return false;

            // Sampling may have retired the decision exactly at zero.
            if (owner.HasValue && DecisionOwnerId != owner)
                return false;

            passControlTurn = turn;
            passControlOwner = owner;
            ObserveTurnClockAfterOperation(nowSeconds);
            return true;
        }

        internal void StopSceneTurnClock(double nowSeconds)
        {
            if (turnClock != null && !isProcessing &&
                (controller.IsDisposed || !controller.IsActive))
                turnClock.TryStop(MatchId, nowSeconds);
        }

        private bool IsTimedOrdinaryDecisionExpired =>
            turnClock != null && turnClock.Snapshot.HasExpired &&
            turnClock.Snapshot.TurnNumber == controller.TurnNumber;

        private TurnClockPauseReason ReadTurnClockPauseReasons()
        {
            var reasons = TurnClockPauseReason.None;
            if (turnClockRequiresPassControl && controller.ActivePlayer != null &&
                !IsPassControlAcknowledged(controller.TurnNumber, controller.ActivePlayer.PlayerId))
                reasons |= TurnClockPauseReason.PassControl;
            if (controller.HasPendingReactionDecision)
                reasons |= TurnClockPauseReason.Reaction;
            if (controller.IsResolving || controller.HasPendingVictory ||
                controller.Reactions.HasPendingSpecialCommitment ||
                (controller.CurrentPhase == MatchPhase.Attack &&
                 controller.Match.HasCommittedAttackThisTurn))
                reasons |= TurnClockPauseReason.AutomaticResolution;
            return reasons;
        }

        private bool TrySampleTurnClock(double nowSeconds)
        {
            if (turnClock == null)
                return true;

            // Synchronize against the existing reaction scheduler's
            // trusted monotonic domain before modifying the turn clock.
            if (GameplayObserverMutationGuard.IsActive ||
                controller.ActivePlayer == null ||
                (turnClock.Snapshot.CapturedAtSeconds.HasValue &&
                 nowSeconds < turnClock.Snapshot.CapturedAtSeconds.Value) ||
                !controller.ReactionScheduling.TryObserveTimestamp(nowSeconds))
                return false;

            if (!turnClock.TryObserve(MatchId, controller.TurnNumber,
                controller.ActivePlayer.PlayerId, nowSeconds, ReadTurnClockPauseReasons()))
                return false;

            // Retire old ordinary snapshots immediately at the deadline.
            // The reaction stamp, if any, remains independent.
            SynchronizeIssuedDecision();
            return true;
        }

        private void ObserveTurnClockAfterOperation(double nowSeconds)
        {
            if (turnClock == null || GameplayObserverMutationGuard.IsActive)
                return;

            if (controller.IsDisposed || !controller.IsActive)
            {
                turnClock.TryStop(MatchId, nowSeconds);
                return;
            }

            // Same timestamp as the pre-operation sample. This captures
            // opening/closing a reaction, committing/resuming resolution,
            // or starting the next turn without charging the wrong state.
            if (controller.ActivePlayer != null)
            {
                turnClock.TryObserve(MatchId, controller.TurnNumber,
                    controller.ActivePlayer.PlayerId, nowSeconds, ReadTurnClockPauseReasons());
                SynchronizeIssuedDecision();
            }
        }

        // Invoked only after the automatic pump has handled all reaction,
        // commitment, victory and integrity priorities. No raw zone edits,
        // no synthetic attack declaration and no AI policy selection.
        private AutomaticResolutionResult AdvanceExpiredTurn(double nowSeconds)
        {
            if (!IsTimedOrdinaryDecisionExpired || controller.ActivePlayer == null)
                return Integrity();

            int owner = controller.ActivePlayer.PlayerId;
            ClearIssuedDecision();
            AutomaticResolutionOperation operation;
            MatchCommandOutcome outcome;

            switch (controller.CurrentPhase)
            {
                case MatchPhase.BeginDraw:
                    operation = AutomaticResolutionOperation.TimeoutBeginDraw;
                    outcome = controller.ResolveBeginDrawWithReactions(owner, nowSeconds).Outcome;
                    break;

                case MatchPhase.EnergyPlacement:
                    operation = AutomaticResolutionOperation.TimeoutCompleteEnergyPhase;
                    outcome = controller.CompleteEnergyPhaseWithReactions(owner, nowSeconds).Outcome;
                    break;

                case MatchPhase.Attack:
                    operation = AutomaticResolutionOperation.TimeoutCompleteAttackPhase;
                    outcome = controller.CompleteAttackPhaseWithReactions(owner, nowSeconds).Outcome;
                    break;

                case MatchPhase.Cleanup:
                    if (controller.CanResolveCleanupExchangeDecision(owner, null))
                    {
                        operation = AutomaticResolutionOperation.TimeoutSkipCleanupExchange;
                        outcome = controller.ResolveCleanupExchangeWithReactions(owner, null, nowSeconds).Outcome;
                    }
                    else
                    {
                        operation = AutomaticResolutionOperation.TimeoutMandatoryCleanup;
                        int? required = controller.GetRequiredCleanupDiscardCount(owner);
                        if (!required.HasValue || required.Value < 0)
                            return Integrity(operation);

                        var eligible = controller.GetEligibleMandatoryCleanupCards(owner)
                            .Select(card => card.InstanceId).OrderBy(id => id).ToArray();
                        if (required.Value > eligible.Length)
                            return Integrity(operation);

                        var selection = eligible.Take(required.Value).ToArray();
                        if (!controller.CanResolveMandatoryCleanup(owner, selection))
                            return Integrity(operation);

                        outcome = controller.ResolveMandatoryCleanupWithReactions(
                            owner, selection, nowSeconds).Outcome;
                    }
                    break;

                case MatchPhase.End:
                    operation = AutomaticResolutionOperation.TimeoutCompleteEndPhase;
                    outcome = controller.CompleteEndPhaseWithReactions(owner, nowSeconds).Outcome;
                    break;

                default:
                    return Integrity();
            }

            return controller.ClassifyAutomaticRecovery(operation, outcome);
        }
    }
}
