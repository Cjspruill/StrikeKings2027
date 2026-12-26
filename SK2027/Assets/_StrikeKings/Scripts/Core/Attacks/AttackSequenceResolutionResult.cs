using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class AttackSequenceResolutionResult
    {
        public int SequenceId { get; }
        public int AttackerId { get; }
        public int DefenderId { get; }
        public int TurnNumber { get; }
        public int RoundNumber { get; }

        public AttackSequenceSelection Sequence { get; }

        public AttackSequenceStatus Status { get; }

        public AttackSequenceTerminationReason TerminationReason { get; }

        public AttackSequenceCleanupResult Cleanup { get; }

        public IReadOnlyList<AttackResult> FinalizedAttacks { get; }

        public IReadOnlyList<int> DiscardedUnresolvedCardInstanceIds
        {
            get;
        }

        public int CommittedAttackCount => Sequence.Count;

        public int FinalizedAttackCount => FinalizedAttacks.Count;

        public int UnresolvedDiscardCount =>
            DiscardedUnresolvedCardInstanceIds.Count;

        public int ContactCount { get; }

        public int MissCount { get; }

        public int BlockedCount { get; }

        public int QualifiedFinisherCount { get; }

        public long FinalizedEnergySpent { get; }

        public long FinalizedDurabilityLost { get; }

        internal MatchState Match { get; }

        public bool IsCompleted =>
            Status == AttackSequenceStatus.Completed;

        public bool IsInterrupted =>
            Status == AttackSequenceStatus.Interrupted;

        public bool EndedByDefeat =>
            TerminationReason == AttackSequenceTerminationReason.Defeat;

        public AttackResult LastFinalizedAttack =>
            FinalizedAttackCount == 0
                ? null
                : FinalizedAttacks[FinalizedAttackCount - 1];

        internal AttackSequenceResolutionResult(
    MatchState match,
    AttackChainResolutionSession session,
    AttackSequenceCleanupResult cleanup)
        {
            Match = match
    ?? throw new ArgumentNullException(nameof(match));

            if (session == null)
                throw new ArgumentNullException(nameof(session));

            if (!cleanup.Success || !cleanup.ResolutionReleased)
            {
                throw new InvalidOperationException(
                    "A sequence result requires successful cleanup.");
            }

            AttackChain chain = session.Chain;

            if (!chain.IsCompleted && !chain.IsInterrupted)
            {
                throw new InvalidOperationException(
                    "The attack sequence must be terminal.");
            }

            if (cleanup.SequenceStatus != chain.Status ||
                cleanup.ResolvedAttemptCount != chain.ResolvedAttemptCount ||
                session.FinalizedAttacks.Count != chain.ResolvedAttemptCount ||
                session.FinalizedAttacks.Count + cleanup.DiscardedCardCount
                    != chain.Sequence.Count)
            {
                throw new InvalidOperationException(
                    "Attack sequence accounting is inconsistent.");
            }

            SequenceId = chain.SequenceId;
            AttackerId = chain.AttackerId;
            DefenderId = chain.DefenderId;

            TurnNumber = chain.TurnNumber;
            RoundNumber = chain.RoundNumber;

            Sequence = chain.Sequence;
            Status = chain.Status;
            TerminationReason = cleanup.Reason;
            Cleanup = cleanup;

            FinalizedAttacks =
                new List<AttackResult>(
                    session.FinalizedAttacks).AsReadOnly();

            DiscardedUnresolvedCardInstanceIds =
                new List<int>(
                    cleanup.DiscardedCardInstanceIds).AsReadOnly();

            foreach (AttackResult attack in FinalizedAttacks)
            {
                if (attack.IsContact)
                    ContactCount++;

                if (attack.IsMiss)
                    MissCount++;

                if (attack.IsBlocked)
                    BlockedCount++;

                if (attack.IsFinisherQualified)
                    QualifiedFinisherCount++;

                FinalizedEnergySpent += attack.EnergySpent;
                FinalizedDurabilityLost += attack.DurabilityLost;
            }
        }
    }
}