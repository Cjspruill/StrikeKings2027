using System;

namespace StrikeKings.Core
{
    public sealed class AttackAttemptPreparationResolver
    {
        private readonly AttackValidator validator;

        public MatchState Match => validator.Match;

        public AttackAttemptPreparationResolver(
            AttackValidator validator)
        {
            this.validator = validator ??
                throw new ArgumentNullException(nameof(validator));
        }

        internal AttackAttemptPreparationResult TryPrepare(
            AttackChain chain,
            int effectCostModifier = 0,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            AttackAttemptValidationResult validation =
                validator.ValidateCommittedAttempt(
                    chain,
                    effectCostModifier,
                    burnOutActive,
                    stunnedActive);

            AttackAttemptPreparationResult Finish(
                AttackAttemptPreparationOutcome outcome,
                AttackContext context = null,
                int? closedChainId = null)
            {
                return new AttackAttemptPreparationResult(
                    outcome,
                    validation,
                    context,
                    closedChainId);
            }

            if (!validation.IsValid)
            {
                return Finish(
                    AttackAttemptPreparationOutcome.ValidationRejected);
            }

            if (!Match.HasCommittedAttackThisTurn ||
                chain.SequenceId !=
                    Match.LastAttackCommitmentTurnNumber)
            {
                return Finish(
                    AttackAttemptPreparationOutcome.CommitmentNotRecorded);
            }

            if (HasResolvingCards())
            {
                return Finish(
                    AttackAttemptPreparationOutcome.ResolvingCardPending);
            }

            AttackLinkEvaluation link = validation.Link.Value;

            int? closedChainId = link.ShouldCloseChain
                ? chain.ActiveChainId
                : null;

            int? attemptChainId = link.ShouldCloseChain
                ? null
                : chain.ActiveChainId;

            var context = new AttackContext(
                chain.AttackerId,
                chain.DefenderId,
                chain.TurnNumber,
                chain.RoundNumber,
                chain.SequenceId,
                chain.Sequence,
                chain.ResolvedAttemptCount,
                validation.Card,
                attemptChainId,
                link.IsLinked);

            var requests = new[]
            {
                new CardTransferRequest(
                    validation.Card.InstanceId,
                    CardZone.CommittedAttack,
                    CardZone.Resolving)
            };

            Action beforeNotification = null;

            if (link.ShouldCloseChain)
            {
                beforeNotification = () =>
                {
                    if (!chain.TryEndChain())
                    {
                        throw new InvalidOperationException(
                            "Unable to close the previous attack chain.");
                    }
                };
            }

            bool transferred =
                Match.ZoneManager.TryTransferCards(
                    requests,
                    beforeNotification);

            if (!transferred)
            {
                return Finish(
                    AttackAttemptPreparationOutcome.TransferRejected);
            }

            return Finish(
                AttackAttemptPreparationOutcome.Prepared,
                context,
                closedChainId);
        }

        private bool HasResolvingCards()
        {
            return Match.PlayerOne.GetZoneCount(
                    CardZone.Resolving) > 0 ||
                Match.PlayerTwo.GetZoneCount(
                    CardZone.Resolving) > 0;
        }
    }
}