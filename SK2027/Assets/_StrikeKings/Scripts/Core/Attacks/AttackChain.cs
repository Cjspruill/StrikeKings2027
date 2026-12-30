using System;

namespace StrikeKings.Core
{
    public sealed class AttackChain
    {
        public int SequenceId { get; }

        public int InitialChainId { get; }

        public int? ActiveChainId { get; private set; }

        public int AttackerId { get; }

        public int DefenderId { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public AttackSequenceSelection Sequence { get; }

        public AttackSequenceStatus Status
        {
            get;
            private set;
        }

        public int ResolvedAttemptCount
        {
            get;
            private set;
        }

        public int TotalContactCount
        {
            get;
            private set;
        }

        public int ChainContactCount
        {
            get;
            private set;
        }

        public AttackTier PreviousChainContactTier
        {
            get;
            private set;
        }

        public AttackContactType LastContactType
        {
            get;
            private set;
        }

        public bool HasBrokenChain
        {
            get;
            private set;
        }

        public bool IsActive =>
            Status == AttackSequenceStatus.Active;

        public bool IsCompleted =>
            Status == AttackSequenceStatus.Completed;

        public bool IsInterrupted =>
            Status == AttackSequenceStatus.Interrupted;

        public bool HasActiveChain =>
            ActiveChainId.HasValue;

        public int RemainingAttemptCount =>
            Sequence.Count - ResolvedAttemptCount;

        public bool HasPendingAttempt =>
            IsActive && RemainingAttemptCount > 0;

        public bool HasLinkCandidate =>
            HasPendingAttempt &&
            HasActiveChain &&
            ChainContactCount > 0;

        public AttackSelection CurrentSelection =>
            HasPendingAttempt
                ? Sequence.Selections[ResolvedAttemptCount]
                : null;

        internal AttackChain(
            int sequenceId,
            int chainId,
            int attackerId,
            int defenderId,
            int turnNumber,
            int roundNumber,
            AttackSequenceSelection sequence)
        {
            ValidatePositive(
                sequenceId,
                nameof(sequenceId));

            ValidatePositive(
                chainId,
                nameof(chainId));

            ValidatePositive(
                turnNumber,
                nameof(turnNumber));

            ValidatePositive(
                roundNumber,
                nameof(roundNumber));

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

            Sequence = sequence ??
                throw new ArgumentNullException(
                    nameof(sequence));

            SequenceId = sequenceId;

            InitialChainId = chainId;
            ActiveChainId = chainId;

            AttackerId = attackerId;
            DefenderId = defenderId;

            TurnNumber = turnNumber;
            RoundNumber = roundNumber;

            Status = AttackSequenceStatus.Active;
        }

        internal bool TryRecordAttempt(
            int cardInstanceId,
            AttackContactType contactType,
            bool isLinkedAttempt)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!CanRecordAttempt(
     cardInstanceId,
     contactType,
     isLinkedAttempt))
            {
                return false;
            }

            bool madeContact =
                contactType == AttackContactType.Contact ||
                contactType == AttackContactType.Blocked;

            if (madeContact)
            {
                TotalContactCount++;

                if (HasActiveChain)
                {
                    ChainContactCount++;

                    PreviousChainContactTier =
                        CurrentSelection.AssignedTier;
                }
            }
            else if (HasActiveChain)
            {
                HasBrokenChain = true;

                CloseChain();
            }

            LastContactType = contactType;

            ResolvedAttemptCount++;

            if (ResolvedAttemptCount == Sequence.Count)
            {
                Status = AttackSequenceStatus.Completed;

                CloseChain();
            }

            return true;
        }

        internal bool TryEndChain()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!IsActive || !HasActiveChain)
                return false;

            CloseChain();

            return true;
        }

        internal bool TryInterrupt()
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (!IsActive)
                return false;

            Status = AttackSequenceStatus.Interrupted;

            CloseChain();

            return true;
        }

        private void CloseChain()
        {
            ActiveChainId = null;

            PreviousChainContactTier =
                AttackTier.None;
        }

        private static bool IsValidContactType(
            AttackContactType contactType)
        {
            return contactType == AttackContactType.Miss ||
                contactType == AttackContactType.ForcedMiss ||
                contactType == AttackContactType.Contact ||
                contactType == AttackContactType.Blocked;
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

        internal bool CanRecordAttempt(
    int cardInstanceId,
    AttackContactType contactType,
    bool isLinkedAttempt)
        {
            if (!HasPendingAttempt ||
                CurrentSelection == null ||
                CurrentSelection.CardInstanceId != cardInstanceId)
            {
                return false;
            }

            bool validContact =
                contactType == AttackContactType.Miss ||
                contactType == AttackContactType.ForcedMiss ||
                contactType == AttackContactType.Contact ||
                contactType == AttackContactType.Blocked;

            if (!validContact)
                return false;

            return isLinkedAttempt == HasLinkCandidate;
        }
    }
}
