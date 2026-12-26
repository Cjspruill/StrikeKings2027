namespace StrikeKings.Core
{
    public readonly struct AttackAttemptValidationResult
    {
        public AttackValidationOutcome Outcome { get; }

        public int? SequenceId { get; }

        public int? AttemptIndex { get; }

        public AttackSelection Selection { get; }

        public CardInstance Card { get; }

        public AttackLinkEvaluation? Link { get; }

        public AttackEnergyCostEvaluation? Cost { get; }

        public bool IsValid =>
            Outcome == AttackValidationOutcome.Valid;

        public int? CardInstanceId =>
            Selection?.CardInstanceId;

        public bool RequiresTierSubstitution =>
            IsValid &&
            Selection != null &&
            Selection.RequestsTierSubstitution;

        internal AttackAttemptValidationResult(
            AttackValidationOutcome outcome,
            int? sequenceId,
            int? attemptIndex,
            AttackSelection selection,
            CardInstance card = null,
            AttackLinkEvaluation? link = null,
            AttackEnergyCostEvaluation? cost = null)
        {
            Outcome = outcome;
            SequenceId = sequenceId;
            AttemptIndex = attemptIndex;
            Selection = selection;
            Card = card;
            Link = link;
            Cost = cost;
        }
    }
}