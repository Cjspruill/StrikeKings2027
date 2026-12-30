using System;

namespace StrikeKings.Core
{
    public sealed class ReactionWindowGameplayEventPayload
        : GameplayEventPayload
    {
        public long ReactionWindowId { get; }

        public string WindowType { get; }

        public long? AttackSequenceId { get; }

        public int? AttackIndex { get; }

        public bool HasAttackContext =>
            AttackSequenceId.HasValue;

        public ReactionWindowGameplayEventPayload(
            long reactionWindowId,
            string windowType,
            long? attackSequenceId = null,
            int? attackIndex = null)
        {
            if (reactionWindowId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reactionWindowId));
            }

            if (string.IsNullOrWhiteSpace(windowType))
            {
                throw new ArgumentException(
                    "Reaction window type is required.",
                    nameof(windowType));
            }

            if (attackSequenceId.HasValue &&
                attackSequenceId.Value <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attackSequenceId));
            }

            if (attackIndex.HasValue &&
                attackIndex.Value < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attackIndex));
            }

            if (attackIndex.HasValue &&
                !attackSequenceId.HasValue)
            {
                throw new ArgumentException(
                    "An attack index requires an " +
                    "attack sequence identifier.",
                    nameof(attackIndex));
            }

            ReactionWindowId = reactionWindowId;
            WindowType = windowType;

            AttackSequenceId = attackSequenceId;
            AttackIndex = attackIndex;
        }
    }
}