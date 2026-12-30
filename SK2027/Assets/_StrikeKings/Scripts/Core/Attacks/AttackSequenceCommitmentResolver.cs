using System;

namespace StrikeKings.Core
{
    public sealed class AttackSequenceCommitmentResolver
    {
        private readonly AttackValidator validator;

        public MatchState Match => validator.Match;

        internal AttackValidator Validator => validator;

        public AttackSequenceCommitmentResolver(
            AttackValidator validator)
        {
            this.validator = validator ??
                throw new ArgumentNullException(nameof(validator));
        }

        internal AttackSequenceCommitmentResult TryCommit(
            int attackerId,
            int defenderId,
            AttackSequenceSelection sequence,
            int effectCostModifier = 0,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            AttackValidationResult validation =
                validator.ValidateDeclaration(
                    attackerId,
                    defenderId,
                    sequence,
                    effectCostModifier,
                    burnOutActive,
                    stunnedActive);

            AttackSequenceCommitmentResult Finish(
                AttackSequenceCommitmentOutcome outcome,
                AttackChain chain = null)
            {
                return new AttackSequenceCommitmentResult(
                    outcome,
                    validation,
                    chain);
            }

            if (!validation.IsValid)
            {
                return Finish(
                    AttackSequenceCommitmentOutcome.ValidationRejected);
            }

            if (!Match.TryBeginResolution())
            {
                return Finish(
                    AttackSequenceCommitmentOutcome.ResolutionRejected);
            }

            bool committed = false;

            try
            {
                if (!Match.CanRecordAttackCommitment(attackerId))
                {
                    return Finish(
                        AttackSequenceCommitmentOutcome.ResolutionRejected);
                }

                var chain = new AttackChain(
                    Match.TurnNumber,
                    Match.TurnNumber,
                    attackerId,
                    defenderId,
                    Match.TurnNumber,
                    Match.RoundNumber,
                    sequence);

                var requests =
                    new CardTransferRequest[sequence.Count];

                for (int i = 0; i < sequence.Count; i++)
                {
                    requests[i] = new CardTransferRequest(
                        sequence.Selections[i].CardInstanceId,
                        CardZone.Hand,
                        CardZone.CommittedAttack);
                }

                committed = Match.ZoneManager.TryTransferCards(
                    requests,
                    () => Match.RecordAttackCommitment(attackerId),
                    GameplayEventType.CardPlayed);

                if (!committed)
                {
                    return Finish(
                        AttackSequenceCommitmentOutcome.TransferRejected);
                }

                return Finish(
                    AttackSequenceCommitmentOutcome.Committed,
                    chain);
            }
            finally
            {
                if (!committed)
                {
                    Match.TryEndResolution();
                }
            }
        }
    }
}
