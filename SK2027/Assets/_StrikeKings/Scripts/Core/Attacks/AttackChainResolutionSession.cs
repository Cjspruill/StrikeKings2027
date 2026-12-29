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

        public AttackAttemptFinalizationResult? LastFinalization
        {
            get;
            internal set;
        }

        public AttackChainResolutionState State
        {
            get;
            internal set;
        }

        public AttackAttemptPreparationResult? CurrentPreparation
        {
            get;
            internal set;
        }

        public AttackAttemptExecution CurrentExecution
        {
            get;
            internal set;
        }

        public AttackResult CurrentAttackResult
        {
            get;
            internal set;
        }

        public AttackSequenceCleanupResult? LastCleanup
        {
            get;
            internal set;
        }

        public AttackSequenceResolutionResult SequenceResult
        {
            get;
            internal set;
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

        public AttackAttemptResolutionResult? CurrentResolution
        {
            get;
            internal set;
        }

        internal void RecordFinalizedAttack(AttackResult attack)
        {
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
            CurrentPreparation = null;
            CurrentExecution = null;
            CurrentResolution = null;
            CurrentAttackResult = null;
        }
    }
}