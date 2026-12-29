namespace StrikeKings.Core
{
    internal sealed partial class ReactionManager
    {
        // Authoritative owner-only copy of the public timing information.
        // The existing legal-action provider supplies selectable choices;
        // the original unclaimed offers never leave ReactionManager.
        internal bool TryCaptureParticipantReaction(
            int playerId, out PlayerDecisionReaction reaction)
        {
            reaction = null;
            if (activeWindow == null || activeContext == null ||
                DecisionOwnerId != playerId ||
                activeWindow.AuthorizedPlayerId != playerId ||
                !activeContext.MatchesWindow(activeWindow) ||
                !IsUsableContext(activeContext) ||
                IsProcessingSelection || HasPendingSpecialCommitment ||
                !controller.IsCurrentScheduledReactionContext(this))
                return false;

            var state = activeWindow.State;
            if (state != ReactionWindowState.AwaitingReadiness &&
                state != ReactionWindowState.Available &&
                state != ReactionWindowState.Claimed)
                return false;

            PlayerDecisionReactionAttack attack = null;

            // Before commitment there is deliberately no attack identity,
            // including any proposed (still-private) opponent card.
            if (activeContext.Timing == SpecialActivationTiming.BeforeOwnAttackAttempt)
            {
                var chain = activeContext.Session?.Chain;
                int? index = activeContext.AttemptIndex;

                if (chain == null || chain.AttackerId != playerId ||
                    !index.HasValue || index.Value < 0 ||
                    index.Value >= chain.Sequence.Count ||
                    index.Value != chain.ResolvedAttemptCount)
                    return false;

                var selection = chain.Sequence.Selections[index.Value];
                var card = controller.ZoneManager.GetCard(selection.CardInstanceId);
                if (card == null || card.OwnerId != playerId ||
                    controller.ZoneManager.GetZone(card.InstanceId) != CardZone.CommittedAttack)
                    return false;

                attack = new PlayerDecisionReactionAttack(
                    chain.AttackerId, chain.DefenderId,
                    new PlayerDecisionCard(card, CardZone.CommittedAttack),
                    selection.AssignedTier);
            }
            else if (activeContext.Timing == SpecialActivationTiming.IncomingAttackBeforeDamage ||
                     activeContext.Timing == SpecialActivationTiming.AfterIncomingAttackDamage)
            {
                var execution = activeContext.Execution;
                var context = execution?.Context;

                if (context == null || context.DefenderId != playerId ||
                    context.Card == null || execution.Accuracy == null)
                    return false;

                // This is the attack already started against the defender,
                // never a pending later link or a future die roll.
                var result = activeContext.Attack;
                if (activeContext.Timing == SpecialActivationTiming.AfterIncomingAttackDamage &&
                    result == null)
                    return false;

                attack = new PlayerDecisionReactionAttack(
                    context.AttackerId, context.DefenderId,
                    new PlayerDecisionCard(context.Card,
                        controller.ZoneManager.GetZone(context.Card.InstanceId)),
                    context.AssignedTier, execution.Accuracy.RawRoll,
                    execution.Accuracy.IsSuccessful, result?.DurabilityLost,
                    result?.ContactType);
            }

            reaction = new PlayerDecisionReaction(
                activeWindow.WindowId, activeWindow.Timing, state,
                state == ReactionWindowState.Available
                    ? activeWindow.RemainingClaimSeconds : (double?)null,
                activeWindow.SequenceId, activeWindow.AttemptIndex, attack);
            return true;
        }
    }
}
