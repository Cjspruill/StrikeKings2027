using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private ReactionOpportunityScheduler reactionScheduling;

        internal ReactionOpportunityScheduler ReactionScheduling =>
            reactionScheduling ??
            (reactionScheduling = new ReactionOpportunityScheduler(this));

        // Shared by every timed gameplay entry point.
        // Recovery commands remain independent.
        private MatchCommandOutcome? PrepareTimedReactionCommand(
            double nowSeconds)
        {
            if (IsDisposed ||
                !ReactionOpportunityScheduler.IsValidTimestamp(nowSeconds))
            {
                return MatchCommandOutcome.InvalidContext;
            }

            if (IsExecutingCommand || IsInitializingMatch ||
                scheduledReactionDispatch.HasValue ||
                (RequiresScheduledReactions &&
                 (ZoneManager.IsPublishingChanges ||
                  (reactionManager != null &&
                   reactionManager.IsProcessingSelection))))
            {
                return MatchCommandOutcome.CommandInProgress;
            }

            if (!ReactionScheduling.TryAdvanceAndConsume(nowSeconds))
            {
                return MatchCommandOutcome.InvalidContext;
            }

            return null;
        }

        // Phase-entry callers can use the same scheduler to
        // offer an own-turn Special opportunity. An automatic
        // attack command uses this exact same opportunity key.
        internal MatchCommandOutcome PrepareOwnTurnReaction(
            int playerId,
            double nowSeconds)
        {
            MatchCommandOutcome? blocked =
                PrepareTimedReactionCommand(nowSeconds) ??
                GetGameplayCommandBlockReason();

            if (blocked.HasValue)
            {
                return blocked.Value;
            }

            if (ActivePlayer == null ||
                ActivePlayer.PlayerId != playerId ||
                CurrentPhase == MatchPhase.None ||
                CurrentPhase == MatchPhase.End)
            {
                return MatchCommandOutcome.InvalidContext;
            }

            return ReactionScheduling.TrySchedule(
                new ReactionOpportunityContext(
                    Match, playerId,
                    SpecialActivationTiming.OwnTurnOpenPhase),
                nowSeconds) ?? MatchCommandOutcome.Completed;
        }

        private MatchCommandOutcome? SchedulePreCommitmentReaction(
            int opponentId,
            double nowSeconds)
        {
            return ReactionScheduling.TrySchedule(
                new ReactionOpportunityContext(
                    Match, opponentId,
                    SpecialActivationTiming.OpponentBeforeCommitment),
                nowSeconds);
        }

        // Lightweight card identity checks before offering
        // windows. Cost/link legality is deliberately evaluated
        // after the own-turn opportunity (e.g. Flow/Burn Out).
        private bool IsReactionSchedulingOwnedHandCard(
            int playerId,
            int instanceId,
            CardType expectedType)
        {
            if (!ZoneManager.TryGetZone(instanceId, out CardZone zone) ||
                zone != CardZone.Hand)
            {
                return false;
            }

            CardInstance card = ZoneManager.GetCard(instanceId);

            return card != null &&
                   card.OwnerId == playerId &&
                   card.CardType == expectedType;
        }

        internal AttackDeclarationCommandResult DeclareAttackSequenceWithReactions(
            int attackerId,
            int defenderId,
            AttackSequenceSelection sequence,
            double nowSeconds)
        {
            MatchPhase before = CurrentPhase;
            int turn = TurnNumber;

            AttackDeclarationCommandResult Reject(
                MatchCommandOutcome outcome)
            {
                return new AttackDeclarationCommandResult(
                    attackerId, defenderId, outcome,
                    before, CurrentPhase, turn);
            }

            MatchCommandOutcome? blocked =
                PrepareTimedReactionCommand(nowSeconds) ??
                GetGameplayCommandBlockReason();

            if (blocked.HasValue)
            {
                return Reject(blocked.Value);
            }

            if (!HasAttackDeclarationPhaseContext(attackerId) ||
                Match.HasCommittedAttackThisTurn ||
                sequence == null ||
                ActivePlayer == null ||
                ActivePlayer.PlayerId != attackerId ||
                Match.GetOpponent(attackerId).PlayerId != defenderId)
            {
                return Reject(MatchCommandOutcome.PhaseRejected);
            }

            foreach (AttackSelection selection in sequence.Selections)
            {
                if (!IsReactionSchedulingOwnedHandCard(
                        attackerId,
                        selection.CardInstanceId,
                        CardType.Attack))
                {
                    return Reject(MatchCommandOutcome.PhaseRejected);
                }
            }

            MatchCommandOutcome own = PrepareOwnTurnReaction(
                attackerId, nowSeconds);

            if (own != MatchCommandOutcome.Completed)
            {
                return Reject(own);
            }

            // Opponent receives a window only when there is
            // a currently legal attack intent.
            if (!CanDeclareAttackSequence(
                    attackerId, defenderId, sequence))
            {
                return Reject(MatchCommandOutcome.PhaseRejected);
            }

            blocked = SchedulePreCommitmentReaction(
                defenderId, nowSeconds);

            if (blocked.HasValue)
            {
                return Reject(blocked.Value);
            }

            // The ordinary authoritative path revalidates
            // all costs, targeting and effects after reactions.
            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.DeclareAttack,
                () => DeclareAttackSequence(
                    attackerId, defenderId, sequence));
        }

        internal NowOrNeverCommandResult PlayNowOrNeverWithReactions(
            int playerId,
            int cardInstanceId,
            double nowSeconds)
        {
            MatchPhase before = CurrentPhase;

            NowOrNeverCommandResult Reject(
                MatchCommandOutcome outcome)
            {
                return new NowOrNeverCommandResult(
                    playerId, outcome, before, CurrentPhase);
            }

            MatchCommandOutcome? blocked =
                PrepareTimedReactionCommand(nowSeconds) ??
                GetGameplayCommandBlockReason();

            if (blocked.HasValue)
            {
                return Reject(blocked.Value);
            }

            if (!HasAttackDeclarationPhaseContext(playerId) ||
                Match.HasCommittedAttackThisTurn ||
                !IsReactionSchedulingOwnedHandCard(
                    playerId, cardInstanceId, CardType.NowOrNever))
            {
                return Reject(MatchCommandOutcome.PhaseRejected);
            }

            MatchCommandOutcome own = PrepareOwnTurnReaction(
                playerId, nowSeconds);

            if (own != MatchCommandOutcome.Completed)
            {
                return Reject(own);
            }

            if (!CanDeclareNowOrNever(playerId, cardInstanceId))
            {
                return Reject(MatchCommandOutcome.PhaseRejected);
            }

            int opponentId = Match.GetOpponent(playerId).PlayerId;

            blocked = SchedulePreCommitmentReaction(
                opponentId, nowSeconds);

            if (blocked.HasValue)
            {
                return Reject(blocked.Value);
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.PlayNowOrNever,
                () => PlayNowOrNever(playerId, cardInstanceId));
        }

        private AttackResolutionCommandResult<T>
            RejectTimedAttackCommand<T>(
                AttackChainResolutionSession session,
                MatchCommandOutcome outcome)
            where T : struct
        {
            return new AttackResolutionCommandResult<T>(
                outcome,
                session?.State,
                session?.State,
                Match.IsResolving);
        }

        internal AttackResolutionCommandResult<AttackChainBeginAttemptResult>
            BeginAttackAttemptWithReactions(
                AttackChainResolutionSession session,
                int expectedAttemptIndex,
                double nowSeconds)
        {
            MatchCommandOutcome? blocked =
                PrepareTimedReactionCommand(nowSeconds) ??
                GetAttackResolutionCommandBlockReason(session);

            if (blocked.HasValue)
            {
                return RejectTimedAttackCommand<AttackChainBeginAttemptResult>(
                    session, blocked.Value);
            }

            if (session.State != AttackChainResolutionState.Ready ||
                session.Chain.ResolvedAttemptCount != expectedAttemptIndex ||
                !session.Chain.HasPendingAttempt ||
                session.CurrentExecution != null ||
                session.CurrentAttackResult != null)
            {
                return RejectTimedAttackCommand<AttackChainBeginAttemptResult>(
                    session, MatchCommandOutcome.PhaseRejected);
            }

            blocked = ReactionScheduling.TrySchedule(
                new ReactionOpportunityContext(
                    Match,
                    session.Chain.AttackerId,
                    SpecialActivationTiming.BeforeOwnAttackAttempt,
                    session,
                    expectedAttemptIndex),
                nowSeconds);

            if (blocked.HasValue)
            {
                return RejectTimedAttackCommand<AttackChainBeginAttemptResult>(
                    session, blocked.Value);
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.BeginAttackAttempt,
                () => BeginAttackAttempt(session, expectedAttemptIndex));
        }

        internal AttackResolutionCommandResult<AttackChainContactResult>
            ResolveAttackContactWithReactions(
                AttackChainResolutionSession session,
                AttackAttemptExecution execution,
                double nowSeconds)
        {
            MatchCommandOutcome? blocked =
                PrepareTimedReactionCommand(nowSeconds) ??
                GetAttackResolutionCommandBlockReason(session);

            if (blocked.HasValue)
            {
                return RejectTimedAttackCommand<AttackChainContactResult>(
                    session, blocked.Value);
            }

            if (session.State != AttackChainResolutionState.AwaitingContact ||
                execution == null ||
                !ReferenceEquals(session.CurrentExecution, execution) ||
                execution.CompletionClaimed ||
                execution.Accuracy == null)
            {
                return RejectTimedAttackCommand<AttackChainContactResult>(
                    session, MatchCommandOutcome.PhaseRejected);
            }

            // Accuracy failure cannot create a before-damage
            // defensive Special opportunity.
            if (execution.Accuracy.IsSuccessful)
            {
                blocked = ReactionScheduling.TrySchedule(
                    new ReactionOpportunityContext(
                        Match,
                        session.Chain.DefenderId,
                        SpecialActivationTiming.IncomingAttackBeforeDamage,
                        session,
                        session.Chain.ResolvedAttemptCount,
                        execution),
                    nowSeconds);

                if (blocked.HasValue)
                {
                    return RejectTimedAttackCommand<AttackChainContactResult>(
                        session, blocked.Value);
                }
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.ResolveAttackContact,
                () => ResolveAttackContact(session, execution));
        }

        internal AttackResolutionCommandResult<AttackChainFinalizationResult>
            FinalizeAttackAttemptWithReactions(
                AttackChainResolutionSession session,
                AttackResult attack,
                double nowSeconds)
        {
            MatchCommandOutcome? blocked =
                PrepareTimedReactionCommand(nowSeconds) ??
                GetAttackResolutionCommandBlockReason(session);

            if (blocked.HasValue)
            {
                return RejectTimedAttackCommand<AttackChainFinalizationResult>(
                    session, blocked.Value);
            }

            if (session.State != AttackChainResolutionState.AwaitingFinalization ||
                attack == null ||
                !ReferenceEquals(session.CurrentAttackResult, attack) ||
                session.CurrentExecution == null ||
                !session.CurrentExecution.CompletionClaimed)
            {
                return RejectTimedAttackCommand<AttackChainFinalizationResult>(
                    session, MatchCommandOutcome.PhaseRejected);
            }

            // Only a surviving defender who received contact
            // can receive this approved post-damage opportunity.
            if (attack.IsContact && !attack.DefenderDefeated)
            {
                blocked = ReactionScheduling.TrySchedule(
                    new ReactionOpportunityContext(
                        Match,
                        session.Chain.DefenderId,
                        SpecialActivationTiming.AfterIncomingAttackDamage,
                        session,
                        session.Chain.ResolvedAttemptCount,
                        session.CurrentExecution,
                        attack),
                    nowSeconds);

                if (blocked.HasValue)
                {
                    return RejectTimedAttackCommand<AttackChainFinalizationResult>(
                        session, blocked.Value);
                }
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.FinalizeAttackAttempt,
                () => FinalizeAttackAttempt(session, attack));
        }
    }
}
