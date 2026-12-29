using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private MatchCommandOutcome? PrepareTimedPhaseAction(
            int playerId,
            MatchPhase expectedPhase,
            double nowSeconds,
            bool offerOwnReaction)
        {
            MatchCommandOutcome? blocked =
                PrepareTimedReactionCommand(nowSeconds) ??
                GetGameplayCommandBlockReason();

            if (blocked.HasValue)
            {
                return blocked;
            }

            if (ActivePlayer == null ||
                ActivePlayer.PlayerId != playerId ||
                CurrentPhase != expectedPhase)
            {
                return MatchCommandOutcome.PhaseRejected;
            }

            if (!offerOwnReaction)
            {
                return null;
            }

            MatchCommandOutcome outcome =
                PrepareOwnTurnReaction(playerId, nowSeconds);

            return outcome == MatchCommandOutcome.Completed
                ? (MatchCommandOutcome?)null
                : outcome;
        }

        private PhaseCompletionCommandResult RejectTimedPhaseCompletion(
            int playerId,
            MatchCommandOutcome outcome)
        {
            return new PhaseCompletionCommandResult(
                playerId,
                outcome,
                CurrentPhase,
                CurrentPhase,
                TurnNumber,
                TurnNumber);
        }

        public BeginDrawCommandResult ResolveBeginDrawWithReactions(
            int playerId,
            double nowSeconds)
        {
            MatchCommandOutcome? blocked = PrepareTimedPhaseAction(
                playerId, MatchPhase.BeginDraw, nowSeconds, true);

            if (blocked.HasValue)
            {
                return new BeginDrawCommandResult(playerId, blocked.Value);
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.BeginDraw,
                () => ResolveBeginDraw(playerId));
        }

        public EnergyPlacementCommandResult ResolveEnergyPlacementWithReactions(
            int playerId,
            int cardInstanceId,
            double nowSeconds)
        {
            // Validate phase and identity before opening an
            // offer. Do not pre-reject an energy placement
            // limit that Deep Breath may legitimately change.
            MatchCommandOutcome? blocked = PrepareTimedPhaseAction(
                playerId, MatchPhase.EnergyPlacement, nowSeconds, false);

            if (blocked.HasValue)
            {
                return new EnergyPlacementCommandResult(
                    playerId, cardInstanceId, blocked.Value);
            }

            if (!IsReactionSchedulingOwnedHandCard(
                    playerId, cardInstanceId, CardType.Energy))
            {
                return new EnergyPlacementCommandResult(
                    playerId, cardInstanceId,
                    MatchCommandOutcome.PhaseRejected);
            }

            MatchCommandOutcome own =
                PrepareOwnTurnReaction(playerId, nowSeconds);

            if (own != MatchCommandOutcome.Completed)
            {
                return new EnergyPlacementCommandResult(
                    playerId, cardInstanceId, own);
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.PlaceEnergy,
                () => ResolveEnergyPlacement(playerId, cardInstanceId));
        }

        public PhaseCompletionCommandResult CompleteEnergyPhaseWithReactions(
            int playerId,
            double nowSeconds)
        {
            MatchCommandOutcome? blocked = PrepareTimedPhaseAction(
                playerId, MatchPhase.EnergyPlacement, nowSeconds, true);

            if (blocked.HasValue)
            {
                return RejectTimedPhaseCompletion(playerId, blocked.Value);
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.CompleteEnergy,
                () => CompleteEnergyPhase(playerId));
        }

        public PhaseCompletionCommandResult CompleteAttackPhaseWithReactions(
            int playerId,
            double nowSeconds)
        {
            // A pass must offer the same own-turn Attack
            // opportunity as a declaration. No opponent
            // pre-commitment window is needed for a pass.
            MatchCommandOutcome? blocked = PrepareTimedPhaseAction(
                playerId,
                MatchPhase.Attack,
                nowSeconds,
                !Match.HasCommittedAttackThisTurn);

            if (blocked.HasValue)
            {
                return RejectTimedPhaseCompletion(playerId, blocked.Value);
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.CompleteAttack,
                () => CompleteAttackPhase(playerId));
        }

        public CleanupExchangeCommandResult ResolveCleanupExchangeWithReactions(
            int playerId,
            int? selectedInstanceId,
            double nowSeconds)
        {
            MatchCommandOutcome? blocked = PrepareTimedPhaseAction(
                playerId, MatchPhase.Cleanup, nowSeconds, true);

            if (blocked.HasValue)
            {
                return new CleanupExchangeCommandResult(
                    playerId, selectedInstanceId, blocked.Value);
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.CleanupExchange,
                () => ResolveCleanupExchange(playerId, selectedInstanceId));
        }

        public MandatoryCleanupCommandResult ResolveMandatoryCleanupWithReactions(
            int playerId,
            IReadOnlyList<int> selectedInstanceIds,
            double nowSeconds)
        {
            MatchCommandOutcome? blocked = PrepareTimedPhaseAction(
                playerId, MatchPhase.Cleanup, nowSeconds, true);

            if (blocked.HasValue)
            {
                return new MandatoryCleanupCommandResult(
                    playerId, blocked.Value, CurrentPhase, CurrentPhase);
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.MandatoryCleanup,
                () => ResolveMandatoryCleanup(playerId, selectedInstanceIds));
        }

        public PhaseCompletionCommandResult CompleteEndPhaseWithReactions(
            int playerId,
            double nowSeconds)
        {
            // End does not support an own-turn reaction.
            MatchCommandOutcome? blocked = PrepareTimedPhaseAction(
                playerId, MatchPhase.End, nowSeconds, false);

            if (blocked.HasValue)
            {
                return RejectTimedPhaseCompletion(playerId, blocked.Value);
            }

            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.CompleteEnd,
                () => CompleteEndPhase(playerId));
        }

        internal AttackResolutionCommandResult<AttackChainInterruptionResult>
            InterruptAttackSequenceWithReactions(
                AttackChainResolutionSession session,
                int expectedResolvedAttemptCount,
                double nowSeconds)
        {
            MatchCommandOutcome? blocked =
                PrepareTimedReactionCommand(nowSeconds) ??
                GetAttackResolutionCommandBlockReason(session);

            if (blocked.HasValue)
            {
                return RejectTimedAttackCommand<AttackChainInterruptionResult>(
                    session, blocked.Value);
            }

            // Interruption is an authority operation, not a
            // new reaction timing. It may not jump a pending
            // decision or unresolved Special commitment.
            return DispatchScheduledGameplayCommand(
                ReactionDispatchAction.InterruptAttack,
                () => InterruptAttackSequence(
                    session, expectedResolvedAttemptCount));
        }
    }
}
