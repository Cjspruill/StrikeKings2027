using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class AttackChainResolutionSession
    {
        public AttackChain Chain { get; }

        private readonly List<AttackResult> finalizedAttacks =
    new List<AttackResult>();

        private readonly IReadOnlyList<AttackResult> finalizedAttackView;

        public IReadOnlyList<AttackResult> FinalizedAttacks =>
            finalizedAttackView;

        private AttackAttemptFinalizationResult? lastFinalization;
        public AttackAttemptFinalizationResult? LastFinalization
        {
            get => lastFinalization;
            internal set
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                lastFinalization = value;
            }
        }

        private AttackChainResolutionState state;
        public AttackChainResolutionState State
        {
            get => state;
            internal set
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                state = value;
            }
        }

        private AttackAttemptPreparationResult? currentPreparation;
        public AttackAttemptPreparationResult? CurrentPreparation
        {
            get => currentPreparation;
            internal set
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                currentPreparation = value;
            }
        }

        private AttackAttemptExecution currentExecution;
        public AttackAttemptExecution CurrentExecution
        {
            get => currentExecution;
            internal set
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                currentExecution = value;
            }
        }

        private AttackResult currentAttackResult;
        public AttackResult CurrentAttackResult
        {
            get => currentAttackResult;
            internal set
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                currentAttackResult = value;
            }
        }

        private AttackSequenceCleanupResult? lastCleanup;
        public AttackSequenceCleanupResult? LastCleanup
        {
            get => lastCleanup;
            internal set
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                lastCleanup = value;
            }
        }

        private AttackSequenceResolutionResult sequenceResult;
        public AttackSequenceResolutionResult SequenceResult
        {
            get => sequenceResult;
            internal set
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                sequenceResult = value;
            }
        }

        public bool IsTerminal =>
            State == AttackChainResolutionState.Completed ||
            State == AttackChainResolutionState.Interrupted ||
            State == AttackChainResolutionState.Failed;

        internal AttackChainResolutionSession(AttackChain chain)
        {
            Chain = chain ??
                throw new ArgumentNullException(nameof(chain));

            State = AttackChainResolutionState.Ready;

            finalizedAttackView = finalizedAttacks.AsReadOnly();
        }

        private AttackAttemptResolutionResult? currentResolution;
        public AttackAttemptResolutionResult? CurrentResolution
        {
            get => currentResolution;
            internal set
            {
                GameplayObserverMutationGuard.ThrowIfActive();
                currentResolution = value;
            }
        }

        internal void RecordFinalizedAttack(AttackResult attack)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (attack == null)
                throw new ArgumentNullException(nameof(attack));

            if (!ReferenceEquals(attack, CurrentAttackResult))
            {
                throw new InvalidOperationException(
                    "Only the current resolved attack can be recorded.");
            }

            if (attack.Context.AttemptIndex != finalizedAttacks.Count ||
                Chain.ResolvedAttemptCount != finalizedAttacks.Count + 1)
            {
                throw new InvalidOperationException(
                    "Finalized attacks must be recorded in sequence order.");
            }

            finalizedAttacks.Add(attack);
        }

        internal void ClearCurrentAttempt()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            CurrentPreparation = null;
            CurrentExecution = null;
            CurrentResolution = null;
            CurrentAttackResult = null;
        }
    }
}
