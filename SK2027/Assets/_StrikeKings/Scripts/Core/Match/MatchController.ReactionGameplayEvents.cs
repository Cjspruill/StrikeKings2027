using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        internal void PublishCommittedReactionEvent(
            ReactionManager manager, ReactionOpportunityContext context,
            GameplayEventType eventType, GameplayEventPayload payload)
        {
            // A legacy fixture may construct an isolated ReactionManager for
            // this controller. Only the match-owned manager feeds history.
            if (IsDisposed || !ReferenceEquals(reactionManager, manager) ||
                context == null || !ReferenceEquals(context.Match, Match) ||
                context.TurnNumber <= 0 || context.RoundNumber <= 0 ||
                !Match.TryGetPlayer(context.AuthorizedPlayerId, out PlayerState source))
                return;

            // The genuine terminal lifecycle may close an already-open
            // window after the match seals. No new windows or submissions
            // can be published outside active gameplay.
            if (!Match.IsActive &&
                !(Match.IsTerminal &&
                    (eventType == GameplayEventType.ReactionWindowCanceled ||
                     eventType == GameplayEventType.ReactionResolved)))
                return;

            int? targetId = null;
            if (context.Session != null)
            {
                var chain = context.Session.Chain;
                targetId = context.AuthorizedPlayerId == chain.AttackerId
                    ? chain.DefenderId : chain.AttackerId;
            }
            else if (context.Timing == SpecialActivationTiming.OpponentBeforeCommitment)
            {
                targetId = context.ActivePlayerId;
            }

            int? targetIndex = null;
            if (targetId.HasValue &&
                Match.TryGetPlayer(targetId.Value, out PlayerState target))
                targetIndex = GetGameplayEventPlayerIndex(target);

            PublishGameplayRecord(eventType,
                turnNumber: context.TurnNumber, roundNumber: context.RoundNumber,
                sourcePlayerIndex: GetGameplayEventPlayerIndex(source),
                targetPlayerIndex: targetIndex, payload: payload);
        }
    }
}
