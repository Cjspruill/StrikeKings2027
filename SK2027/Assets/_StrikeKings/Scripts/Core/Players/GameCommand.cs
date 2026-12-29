using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    // Pure immutable participant request. Constructing a command does not
    // authorize it, evaluate gameplay legality, or mutate a match.
    public sealed class GameCommand
    {
        public Guid CommandId { get; }
        public int PlayerId { get; }
        public GameCommandContext Context { get; }
        public GameCommandType Type { get; }

        // Only the payload applicable to Type is populated.
        public int? CardInstanceId { get; }
        public int? DefenderId { get; }
        public AttackSequenceSelection AttackSequence { get; }
        public IReadOnlyList<int> CleanupCardInstanceIds { get; }
        public int? ReactionWindowId { get; }
        public ReactionChoice? SelectedReactionChoice { get; }

        public bool IsReactionCommand =>
            Type == GameCommandType.ConfirmReactionReadiness ||
            Type == GameCommandType.ClaimReaction ||
            Type == GameCommandType.SelectReactionChoice ||
            Type == GameCommandType.DeclineReaction;

        private GameCommand(
            Guid commandId,
            int playerId,
            GameCommandContext context,
            GameCommandType type,
            int? cardInstanceId = null,
            int? defenderId = null,
            AttackSequenceSelection attackSequence = null,
            IReadOnlyList<int> cleanupCardInstanceIds = null,
            int? reactionWindowId = null,
            ReactionChoice? selectedReactionChoice = null)
        {
            if (commandId == Guid.Empty)
                throw new ArgumentException("Command identity is required.", nameof(commandId));
            if (playerId < 0)
                throw new ArgumentOutOfRangeException(nameof(playerId));
            if (!context.IsValid)
                throw new ArgumentException("A valid decision context is required.", nameof(context));

            CommandId = commandId;
            PlayerId = playerId;
            Context = context;
            Type = type;
            CardInstanceId = cardInstanceId;
            DefenderId = defenderId;
            AttackSequence = attackSequence;
            CleanupCardInstanceIds = cleanupCardInstanceIds;
            ReactionWindowId = reactionWindowId;
            SelectedReactionChoice = selectedReactionChoice;
        }

        // Turn commands that carry no additional selections.
        public static GameCommand CreateTurnAction(
            Guid commandId,
            int playerId,
            GameCommandContext context,
            GameCommandType type)
        {
            switch (type)
            {
                case GameCommandType.BeginDraw:
                case GameCommandType.CompleteEnergyPhase:
                case GameCommandType.CompleteAttackPhase:
                case GameCommandType.CompleteEndPhase:
                    return new GameCommand(commandId, playerId, context, type);

                default:
                    throw new ArgumentOutOfRangeException(nameof(type),
                        "This action requires a different command factory.");
            }
        }

        // Operations selecting exactly one positive card instance identity.
        public static GameCommand CreateCardAction(
            Guid commandId,
            int playerId,
            GameCommandContext context,
            GameCommandType type,
            int cardInstanceId)
        {
            if (type != GameCommandType.PlaceEnergy &&
                type != GameCommandType.RetrieveDiscardedEnergy &&
                type != GameCommandType.PlayNowOrNever)
            {
                throw new ArgumentOutOfRangeException(nameof(type));
            }

            ValidateCardId(cardInstanceId, nameof(cardInstanceId));

            return new GameCommand(commandId, playerId, context, type,
                cardInstanceId: cardInstanceId);
        }

        public static GameCommand DeclareAttackSequence(
            Guid commandId,
            int playerId,
            GameCommandContext context,
            int defenderId,
            AttackSequenceSelection sequence)
        {
            if (defenderId < 0 || defenderId == playerId)
                throw new ArgumentOutOfRangeException(nameof(defenderId));
            if (sequence == null)
                throw new ArgumentNullException(nameof(sequence));

            // The existing sealed sequence and its selections are immutable.
            return new GameCommand(commandId, playerId, context,
                GameCommandType.DeclareAttackSequence,
                defenderId: defenderId,
                attackSequence: sequence);
        }

        // Null is an explicit decision to skip the optional exchange.
        public static GameCommand ResolveCleanupExchange(
            Guid commandId,
            int playerId,
            GameCommandContext context,
            int? selectedCardInstanceId)
        {
            if (selectedCardInstanceId.HasValue)
                ValidateCardId(selectedCardInstanceId.Value,
                    nameof(selectedCardInstanceId));

            return new GameCommand(commandId, playerId, context,
                GameCommandType.ResolveCleanupExchange,
                cardInstanceId: selectedCardInstanceId);
        }

        // Zero selected cards is valid structurally. Whether cleanup requires
        // zero or more cards is determined later by the live gameplay rules.
        public static GameCommand ResolveMandatoryCleanup(
            Guid commandId,
            int playerId,
            GameCommandContext context,
            IReadOnlyList<int> selectedCardInstanceIds)
        {
            if (selectedCardInstanceIds == null)
                throw new ArgumentNullException(nameof(selectedCardInstanceIds));

            var copy = new List<int>(selectedCardInstanceIds.Count);
            var seen = new HashSet<int>();

            foreach (int cardId in selectedCardInstanceIds)
            {
                ValidateCardId(cardId, nameof(selectedCardInstanceIds));
                if (!seen.Add(cardId))
                    throw new ArgumentException(
                        "A cleanup card cannot be selected twice.",
                        nameof(selectedCardInstanceIds));

                copy.Add(cardId);
            }

            return new GameCommand(commandId, playerId, context,
                GameCommandType.ResolveMandatoryCleanup,
                cleanupCardInstanceIds: copy.AsReadOnly());
        }

        public static GameCommand CreateReactionAction(
            Guid commandId,
            int playerId,
            GameCommandContext context,
            GameCommandType type,
            int reactionWindowId)
        {
            if (type != GameCommandType.ConfirmReactionReadiness &&
                type != GameCommandType.ClaimReaction &&
                type != GameCommandType.DeclineReaction)
            {
                throw new ArgumentOutOfRangeException(nameof(type));
            }

            ValidateWindowId(reactionWindowId);

            return new GameCommand(commandId, playerId, context, type,
                reactionWindowId: reactionWindowId);
        }

        public static GameCommand SelectReactionChoice(
            Guid commandId,
            int playerId,
            GameCommandContext context,
            int reactionWindowId,
            ReactionChoice choice)
        {
            ValidateWindowId(reactionWindowId);
            if (!choice.IsValid)
                throw new ArgumentException("A valid reaction choice is required.", nameof(choice));

            return new GameCommand(commandId, playerId, context,
                GameCommandType.SelectReactionChoice,
                reactionWindowId: reactionWindowId,
                selectedReactionChoice: choice);
        }

        private static void ValidateCardId(int cardInstanceId, string parameterName)
        {
            if (cardInstanceId <= 0)
                throw new ArgumentOutOfRangeException(parameterName);
        }

        private static void ValidateWindowId(int reactionWindowId)
        {
            if (reactionWindowId <= 0)
                throw new ArgumentOutOfRangeException(nameof(reactionWindowId));
        }
    }
}
