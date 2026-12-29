using System;

namespace StrikeKings.Core
{
    // P05: a match-scoped, read-only query boundary. This is not a
    // command processor. Nothing here dispatches, consumes or advances.
    internal sealed partial class LegalActionProvider
    {
        private readonly MatchController controller;
        private readonly Guid matchId;

        internal LegalActionProvider(MatchController controller, Guid matchId)
        {
            this.controller = controller ??
                throw new ArgumentNullException(nameof(controller));

            if (matchId == Guid.Empty)
                throw new ArgumentException("Match identity is required.", nameof(matchId));

            if (!controller.RequiresScheduledReactions)
                throw new ArgumentException(
                    "Legal actions require a reaction-aware gameplay match.",
                    nameof(controller));

            this.matchId = matchId;
        }

        // currentContext is supplied by the trusted decision authority
        // (P07), never adopted from the incoming command.
        internal bool IsLegal(GameCommand command, GameCommandContext currentContext)
        {
            if (command == null ||
                !IsCurrentContext(currentContext) ||
                command.Context != currentContext ||
                !controller.Match.TryGetPlayer(command.PlayerId, out PlayerState player) ||
                player.IsDisposed || !player.IsActive)
            {
                return false;
            }

            if (command.IsReactionCommand)
            {
                return command.ReactionWindowId.HasValue &&
                       controller.Reactions.CanSubmitReactionDecision(
                           command.PlayerId,
                           command.ReactionWindowId.Value,
                           command.Type,
                           command.SelectedReactionChoice);
            }

            if (!controller.Reactions.CanProcessTurnDecision(command.PlayerId) ||
                controller.HasPendingReactionDecision)
            {
                return false;
            }

            int playerId = command.PlayerId;

            switch (command.Type)
            {
                case GameCommandType.BeginDraw:
                    return controller.CanResolveBeginDraw(playerId);

                case GameCommandType.PlaceEnergy:
                    return command.CardInstanceId.HasValue &&
                           controller.CanPlaceEnergy(playerId, command.CardInstanceId.Value);

                case GameCommandType.RetrieveDiscardedEnergy:
                    return command.CardInstanceId.HasValue &&
                           controller.CanRetrieveCyrusEnergy(playerId, command.CardInstanceId.Value);

                case GameCommandType.CompleteEnergyPhase:
                    return controller.CanCompleteEnergyPhase(playerId);

                case GameCommandType.DeclareAttackSequence:
                    return command.DefenderId.HasValue && command.AttackSequence != null &&
                           controller.Match.GetOpponent(playerId).PlayerId == command.DefenderId.Value &&
                           controller.CanDeclareAttackSequence(playerId,
                               command.DefenderId.Value, command.AttackSequence);

                case GameCommandType.PlayNowOrNever:
                    return command.CardInstanceId.HasValue &&
                           controller.CanDeclareNowOrNever(playerId, command.CardInstanceId.Value);

                case GameCommandType.CompleteAttackPhase:
                    return controller.CanCompleteAttackPhase(playerId);

                case GameCommandType.ResolveCleanupExchange:
                    return controller.CanResolveCleanupExchangeDecision(
                        playerId, command.CardInstanceId);

                case GameCommandType.ResolveMandatoryCleanup:
                    return command.CleanupCardInstanceIds != null &&
                           controller.CanResolveMandatoryCleanup(
                               playerId, command.CleanupCardInstanceIds);

                case GameCommandType.CompleteEndPhase:
                    return controller.CanCompleteEndPhase(playerId);

                default:
                    return false;
            }
        }

        private bool IsCurrentContext(GameCommandContext context)
        {
            return context.IsValid &&
                   context.MatchId == matchId &&
                   !controller.IsDisposed &&
                   controller.IsActive &&
                   !controller.IsInitializingMatch &&
                   !controller.IsExecutingCommand &&
                   !controller.ZoneManager.IsPublishingChanges &&
                   !controller.HasPendingVictory &&
                   context.TurnNumber == controller.TurnNumber &&
                   context.RoundNumber == controller.RoundNumber &&
                   context.Phase == controller.CurrentPhase;
        }
    }
}
