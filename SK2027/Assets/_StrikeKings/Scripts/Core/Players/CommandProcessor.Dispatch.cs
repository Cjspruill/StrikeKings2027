namespace StrikeKings.Core
{
    internal sealed partial class CommandProcessor
    {
        private CommandProcessingResult Dispatch(GameCommand command, double nowSeconds)
        {
            int playerId = command.PlayerId;

            switch (command.Type)
            {
                case GameCommandType.BeginDraw:
                    return FromGameplay(command, controller.ResolveBeginDrawWithReactions(
                        playerId, nowSeconds).Outcome);

                case GameCommandType.PlaceEnergy:
                    return FromGameplay(command, controller.ResolveEnergyPlacementWithReactions(
                        playerId, command.CardInstanceId.Value, nowSeconds).Outcome);

                case GameCommandType.RetrieveDiscardedEnergy:
                    MatchCommandOutcome retrievalOutcome = controller.RetrieveCyrusEnergyWithReactions(
                        playerId, command.CardInstanceId.Value, nowSeconds, out var retrieval);
                    return FromGameplay(command, retrievalOutcome,
                        cardOperationOutcome: retrieval?.Outcome);

                case GameCommandType.CompleteEnergyPhase:
                    return FromGameplay(command, controller.CompleteEnergyPhaseWithReactions(
                        playerId, nowSeconds).Outcome);

                case GameCommandType.DeclareAttackSequence:
                    var declaration = controller.DeclareAttackSequenceWithReactions(
                        playerId, command.DefenderId.Value, command.AttackSequence, nowSeconds);

                    return FromGameplay(command, declaration.Outcome,
                        committed: declaration.WasCommitted,
                        requiresRecovery: declaration.RequiresIntegrityRecovery);

                case GameCommandType.PlayNowOrNever:
                    var attempt = controller.PlayNowOrNeverWithReactions(
                        playerId, command.CardInstanceId.Value, nowSeconds);

                    return FromGameplay(command, attempt.Outcome,
                        committed: attempt.WasCommitted, finalized: attempt.WasFinalized);

                case GameCommandType.CompleteAttackPhase:
                    return FromGameplay(command, controller.CompleteAttackPhaseWithReactions(
                        playerId, nowSeconds).Outcome);

                case GameCommandType.ResolveCleanupExchange:
                    return FromGameplay(command, controller.ResolveCleanupExchangeWithReactions(
                        playerId, command.CardInstanceId, nowSeconds).Outcome);

                case GameCommandType.ResolveMandatoryCleanup:
                    return FromGameplay(command, controller.ResolveMandatoryCleanupWithReactions(
                        playerId, command.CleanupCardInstanceIds, nowSeconds).Outcome);

                case GameCommandType.CompleteEndPhase:
                    return FromGameplay(command, controller.CompleteEndPhaseWithReactions(
                        playerId, nowSeconds).Outcome);

                case GameCommandType.ConfirmReactionReadiness:
                    return FromReactionBoolean(command, controller.Reactions.TryConfirmReadiness(
                        command.ReactionWindowId.Value, playerId, nowSeconds));

                case GameCommandType.ClaimReaction:
                    return FromReactionBoolean(command, controller.Reactions.TryClaim(
                        command.ReactionWindowId.Value, playerId, nowSeconds));

                case GameCommandType.DeclineReaction:
                    return FromReactionBoolean(command, controller.Reactions.TryDecline(
                        command.ReactionWindowId.Value, playerId, nowSeconds));

                case GameCommandType.SelectReactionChoice:
                    return FromReactionSelection(command,
                        controller.Reactions.TrySelectReactionChoice(
                            command.ReactionWindowId.Value, playerId,
                            command.SelectedReactionChoice.Value));

                default:
                    throw new System.InvalidOperationException(
                        "No participant dispatch exists for this command type.");
            }
        }

        private CommandProcessingResult FromGameplay(
            GameCommand command,
            MatchCommandOutcome gameplay,
            bool committed = false,
            bool finalized = false,
            bool requiresRecovery = false,
            PlayerCardOperationOutcome? cardOperationOutcome = null)
        {
            CommandProcessingOutcome outcome;

            if (gameplay == MatchCommandOutcome.MatchCompleted)
                outcome = CommandProcessingOutcome.MatchCompleted;
            else if (gameplay == MatchCommandOutcome.Completed)
                outcome = CommandProcessingOutcome.Completed;
            else if (gameplay == MatchCommandOutcome.PendingReaction)
                outcome = CommandProcessingOutcome.PendingReaction;
            else if (requiresRecovery || controller.HasPendingVictory ||
                     (command.Type == GameCommandType.PlayNowOrNever && committed && !finalized))
                outcome = CommandProcessingOutcome.ResolutionPending;
            else
                outcome = CommandProcessingOutcome.DispatchRejected;

            return new CommandProcessingResult(command, outcome, true,
                gameplayOutcome: gameplay, cardOperationOutcome: cardOperationOutcome,
                wasCommitted: committed, wasFinalized: finalized);
        }

        private static CommandProcessingResult FromReactionBoolean(
            GameCommand command, bool success) =>
            new CommandProcessingResult(command,
                success ? CommandProcessingOutcome.Completed :
                    CommandProcessingOutcome.DispatchRejected, true);

        private static CommandProcessingResult FromReactionSelection(
            GameCommand command, ReactionSelectionResult result)
        {
            CommandProcessingOutcome outcome;

            if (result.IsMatchCompleted)
                outcome = CommandProcessingOutcome.MatchCompleted;
            else if (result.Outcome == ReactionSelectionOutcome.FinalizationPending ||
                     result.Outcome == ReactionSelectionOutcome.VictoryPending)
                outcome = CommandProcessingOutcome.ResolutionPending;
            else if (result.Success ||
                     result.Outcome == ReactionSelectionOutcome.FinalizedWithoutSuccessfulEffect)
                outcome = CommandProcessingOutcome.Completed;
            else
                outcome = CommandProcessingOutcome.DispatchRejected;

            // A finalized unsuccessful effect is still a consumed
            // participant decision; keep its precise gameplay outcome.
            return new CommandProcessingResult(command, outcome, true,
                reactionOutcome: result.Outcome,
                wasCommitted: result.WasCommitted, wasFinalized: result.WasFinalized);
        }
    }
}
