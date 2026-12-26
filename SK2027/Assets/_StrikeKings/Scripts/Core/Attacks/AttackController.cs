using System;

namespace StrikeKings.Core
{
    public sealed partial class AttackController
    {
        private readonly AttackSequenceCommitmentResolver commitment;
        private readonly AttackChainResolver chains;

        private bool isDeclaringSequence;

        public MatchState Match => commitment.Validator.Match;

        public AttackChainResolutionSession ActiveSession =>
            chains.ActiveSession;

        public bool IsDeclaringSequence =>
            isDeclaringSequence;

        public bool HasActiveSequence =>
            ActiveSession != null && !ActiveSession.IsTerminal;

        public AttackSequenceResolutionResult LatestSequenceResult =>
            ActiveSession?.SequenceResult;

        private bool isExecutingAttemptOperation;

        public bool IsExecutingAttemptOperation =>
            isExecutingAttemptOperation;

        internal AttackController(
            AttackSequenceCommitmentResolver commitment,
            AttackChainResolver chains)
        {
            this.commitment = commitment
                ?? throw new ArgumentNullException(nameof(commitment));

            this.chains = chains
                ?? throw new ArgumentNullException(nameof(chains));

            if (!ReferenceEquals(
                    commitment.Validator.Match,
                    chains.Match))
            {
                throw new ArgumentException(
                    "Attack resolvers must belong to the same match.",
                    nameof(chains));
            }
        }

        internal AttackValidationResult ValidateDeclaration(
            int attackerId,
            int defenderId,
            AttackSequenceSelection sequence,
            int effectCostModifier = 0,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            return commitment.Validator.ValidateDeclaration(
                attackerId,
                defenderId,
                sequence,
                effectCostModifier,
                burnOutActive,
                stunnedActive);
        }

        internal AttackDeclarationResult TryDeclareSequence(
            int attackerId,
            int defenderId,
            AttackSequenceSelection sequence,
            int effectCostModifier = 0,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            if (isDeclaringSequence)
            {
                return new AttackDeclarationResult(
                    AttackDeclarationOutcome.DeclarationInProgress);
            }

            if (HasActiveSequence || isExecutingAttemptOperation)
            {
                return new AttackDeclarationResult(
                    AttackDeclarationOutcome.SequenceInProgress);
            }

            isDeclaringSequence = true;

            try
            {
                AttackSequenceCommitmentResult committed =
                    commitment.TryCommit(
                        attackerId,
                        defenderId,
                        sequence,
                        effectCostModifier,
                        burnOutActive,
                        stunnedActive);

                if (!committed.Success)
                {
                    return new AttackDeclarationResult(
                        AttackDeclarationOutcome.CommitmentRejected,
                        committed);
                }

                if (!chains.TryCreateSession(
                        committed,
                        out AttackChainResolutionSession session))
                {
                    return new AttackDeclarationResult(
                        AttackDeclarationOutcome.SessionCreationRejected,
                        committed);
                }

                return new AttackDeclarationResult(
                    AttackDeclarationOutcome.Declared,
                    committed,
                    session);
            }
            finally
            {
                isDeclaringSequence = false;
            }
        }
    }
}