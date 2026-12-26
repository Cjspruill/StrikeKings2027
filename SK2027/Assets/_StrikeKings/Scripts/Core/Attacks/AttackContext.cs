using System;

namespace StrikeKings.Core
{
    public sealed class AttackContext
    {
        public int AttackerId { get; }

        public int DefenderId { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public int SequenceId { get; }

        public int? ChainId { get; }

        public AttackSequenceSelection Sequence { get; }

        public int AttemptIndex { get; }

        public CardInstance Card { get; }

        public AttackCardData Definition { get; }

        public bool IsLinkedAttempt { get; }

        public AttackSelection Selection =>
            Sequence.Selections[AttemptIndex];

        public AttackTier AssignedTier =>
            Selection.AssignedTier;

        public bool RequestsTierSubstitution =>
            Selection.RequestsTierSubstitution;

        public int AttemptNumber =>
            AttemptIndex + 1;

        public bool IsFirstAttempt =>
            AttemptIndex == 0;

        public bool IsLastAttempt =>
            AttemptIndex == Sequence.Count - 1;

        public bool HasChain =>
            ChainId.HasValue;

        internal AttackContext(
            int attackerId,
            int defenderId,
            int turnNumber,
            int roundNumber,
            int sequenceId,
            AttackSequenceSelection sequence,
            int attemptIndex,
            CardInstance card,
            int? chainId = null,
            bool isLinkedAttempt = false)
        {
            if (attackerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attackerId));
            }

            if (defenderId < 0 ||
                defenderId == attackerId)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(defenderId));
            }

            ValidatePositive(
                turnNumber,
                nameof(turnNumber));

            ValidatePositive(
                roundNumber,
                nameof(roundNumber));

            ValidatePositive(
                sequenceId,
                nameof(sequenceId));

            if (sequence == null)
            {
                throw new ArgumentNullException(
                    nameof(sequence));
            }

            if (attemptIndex < 0 ||
                attemptIndex >= sequence.Count)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attemptIndex));
            }

            if (card == null)
            {
                throw new ArgumentNullException(
                    nameof(card));
            }

            if (card.OwnerId != attackerId)
            {
                throw new ArgumentException(
                    "The selected card must belong to " +
                    "the attacker.",
                    nameof(card));
            }

            if (card.InstanceId !=
                sequence.Selections[attemptIndex]
                    .CardInstanceId)
            {
                throw new ArgumentException(
                    "The card must match the selected " +
                    "attack instance.",
                    nameof(card));
            }

            if (!(card.Definition is AttackCardData definition))
            {
                throw new ArgumentException(
                    "The selected card must be an attack.",
                    nameof(card));
            }

            if (chainId.HasValue)
            {
                ValidatePositive(
                    chainId.Value,
                    nameof(chainId));
            }

            if (isLinkedAttempt &&
                (attemptIndex == 0 || !chainId.HasValue))
            {
                throw new ArgumentException(
                    "A linked attempt requires a preceding " +
                    "attack and a valid chain identity.",
                    nameof(isLinkedAttempt));
            }

            AttackerId = attackerId;
            DefenderId = defenderId;

            TurnNumber = turnNumber;
            RoundNumber = roundNumber;

            SequenceId = sequenceId;
            ChainId = chainId;

            Sequence = sequence;
            AttemptIndex = attemptIndex;

            Card = card;
            Definition = definition;

            IsLinkedAttempt = isLinkedAttempt;
        }

        private static void ValidatePositive(
            int value,
            string parameterName)
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName);
            }
        }
    }
}