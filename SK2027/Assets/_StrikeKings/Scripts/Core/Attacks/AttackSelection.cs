using System;

namespace StrikeKings.Core
{
    public sealed class AttackSelection
    {
        public int CardInstanceId { get; }

        public AttackTier AssignedTier { get; }

        public bool RequestsTierSubstitution { get; }

        public AttackSelection(
            int cardInstanceId,
            AttackTier assignedTier,
            bool requestsTierSubstitution = false)
        {
            if (cardInstanceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(cardInstanceId));
            }

            if (assignedTier != AttackTier.Tier1 &&
                assignedTier != AttackTier.Tier2 &&
                assignedTier != AttackTier.Tier3)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(assignedTier));
            }

            CardInstanceId = cardInstanceId;
            AssignedTier = assignedTier;

            RequestsTierSubstitution =
                requestsTierSubstitution;
        }
    }
}