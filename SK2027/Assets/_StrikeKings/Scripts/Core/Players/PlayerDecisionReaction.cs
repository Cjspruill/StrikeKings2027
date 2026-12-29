namespace StrikeKings.Core
{
    // Only the single already-observable attack at the reaction timing.
    // Never includes the entire opponent sequence, a live execution,
    // or an unperformed accuracy roll.
    internal sealed class PlayerDecisionReactionAttack
    {
        internal int AttackerId { get; }
        internal int DefenderId { get; }
        internal PlayerDecisionCard Card { get; }
        internal AttackTier AssignedTier { get; }
        internal int? RawAccuracyRoll { get; }
        internal bool? AccuracySucceeded { get; }
        internal int? DurabilityLost { get; }
        internal AttackContactType? ContactType { get; }

        internal PlayerDecisionReactionAttack(
            int attackerId,
            int defenderId,
            PlayerDecisionCard card,
            AttackTier assignedTier,
            int? rawAccuracyRoll = null,
            bool? accuracySucceeded = null,
            int? durabilityLost = null,
            AttackContactType? contactType = null)
        {
            AttackerId = attackerId;
            DefenderId = defenderId;
            Card = card;
            AssignedTier = assignedTier;
            RawAccuracyRoll = rawAccuracyRoll;
            AccuracySucceeded = accuracySucceeded;
            DurabilityLost = durabilityLost;
            ContactType = contactType;
        }
    }

    internal sealed class PlayerDecisionReaction
    {
        internal int WindowId { get; }
        internal SpecialActivationTiming Timing { get; }
        internal ReactionWindowState State { get; }

        // A readiness or claimed decision has no running deadline.
        internal double? RemainingClaimSeconds { get; }
        internal int? SequenceId { get; }
        internal int? AttemptIndex { get; }
        internal PlayerDecisionReactionAttack Attack { get; }

        internal PlayerDecisionReaction(
            int windowId,
            SpecialActivationTiming timing,
            ReactionWindowState state,
            double? remainingClaimSeconds,
            int? sequenceId,
            int? attemptIndex,
            PlayerDecisionReactionAttack attack)
        {
            WindowId = windowId;
            Timing = timing;
            State = state;
            RemainingClaimSeconds = remainingClaimSeconds;
            SequenceId = sequenceId;
            AttemptIndex = attemptIndex;
            Attack = attack;
        }
    }
}
