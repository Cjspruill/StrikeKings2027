namespace StrikeKings.Core
{
    public readonly struct AttackValidationResult
    {
        public AttackValidationOutcome Outcome { get; }

        public int AttackerId { get; }

        public int DefenderId { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public int? RejectedSelectionIndex { get; }

        public int? RejectedCardInstanceId { get; }

        public AttackEnergyCostEvaluation? InitialCost { get; }

        public AttackSequenceEnergyEvaluation? SequenceEnergy { get; }

        public bool IsValid =>
            Outcome == AttackValidationOutcome.Valid;

        internal AttackValidationResult(
            AttackValidationOutcome outcome,
            int attackerId,
            int defenderId,
            int turnNumber,
            int roundNumber,
            int? rejectedSelectionIndex = null,
            int? rejectedCardInstanceId = null,
            AttackEnergyCostEvaluation? initialCost = null,
            AttackSequenceEnergyEvaluation? sequenceEnergy = null)
        {
            Outcome = outcome;
            AttackerId = attackerId;
            DefenderId = defenderId;
            TurnNumber = turnNumber;
            RoundNumber = roundNumber;

            RejectedSelectionIndex = rejectedSelectionIndex;
            RejectedCardInstanceId = rejectedCardInstanceId;
            InitialCost = initialCost;
            SequenceEnergy = sequenceEnergy;
        }
    }
}
