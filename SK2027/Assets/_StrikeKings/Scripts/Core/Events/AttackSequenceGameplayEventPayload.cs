using System;

namespace StrikeKings.Core
{
    public sealed class AttackSequenceGameplayEventPayload
        : GameplayEventPayload
    {
        public long AttackSequenceId { get; }

        public int CommittedAttackCount { get; }

        public int ResolvedAttackCount { get; }

        public int CanceledAttackCount { get; }

        public int RemainingAttackCount =>
            CommittedAttackCount -
            ResolvedAttackCount -
            CanceledAttackCount;

        public bool IsFullyAccountedFor =>
            RemainingAttackCount == 0;

        public AttackSequenceGameplayEventPayload(
            long attackSequenceId,
            int committedAttackCount,
            int resolvedAttackCount,
            int canceledAttackCount)
        {
            if (attackSequenceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attackSequenceId));
            }

            if (committedAttackCount <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(committedAttackCount));
            }

            if (resolvedAttackCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(resolvedAttackCount));
            }

            if (canceledAttackCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(canceledAttackCount));
            }

            long accountedCount =
                (long)resolvedAttackCount +
                canceledAttackCount;

            if (accountedCount > committedAttackCount)
            {
                throw new ArgumentException(
                    "Accounted attacks cannot exceed " +
                    "committed attacks.");
            }

            AttackSequenceId = attackSequenceId;

            CommittedAttackCount = committedAttackCount;
            ResolvedAttackCount = resolvedAttackCount;
            CanceledAttackCount = canceledAttackCount;
        }
    }
}