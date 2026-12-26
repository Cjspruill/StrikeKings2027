using System;

namespace StrikeKings.Core
{
    public sealed partial class AttackAttemptExecutionResolver
    {
        private readonly AccuracyResolver accuracyResolver;

        public MatchState Match { get; }

        public AttackAttemptExecutionResolver(
            MatchState match,
            AccuracyResolver accuracyResolver)
        {
            Match = match ??
                throw new ArgumentNullException(nameof(match));

            this.accuracyResolver = accuracyResolver ??
                throw new ArgumentNullException(
                    nameof(accuracyResolver));
        }

        internal AttackAttemptStartResult TryBegin(
            AttackChain chain,
            AttackAttemptPreparationResult preparation,
            int thresholdModifier = 0,
            int effectRollModifier = 0)
        {
            AttackAttemptStartResult Finish(
                AttackAttemptStartOutcome outcome,
                AttackAttemptExecution execution = null,
                AttackCostTransactionResolver costResolver = null)
            {
                return new AttackAttemptStartResult(
                    outcome,
                    execution,
                    costResolver);
            }

            if (!preparation.Success ||
                preparation.Context == null ||
                !preparation.Validation.IsValid ||
                !preparation.Validation.Link.HasValue ||
                !preparation.Validation.Cost.HasValue)
            {
                return Finish(
                    AttackAttemptStartOutcome.InvalidPreparation);
            }

            AttackContext context = preparation.Context;

            if (!ValidateLiveContext(
                chain,
                context,
                out PlayerState attacker))
            {
                return Finish(
                    AttackAttemptStartOutcome.StalePreparation);
            }

            int fighterRollModifier =
                attacker.AbilityResolver
                    .GetOrdinaryAttackAccuracyModifier(
                        context.Definition.IsKick);

            int rollModifier = checked(
                fighterRollModifier + effectRollModifier);

            if (!preparation.TryClaimExecution())
            {
                return Finish(
                    AttackAttemptStartOutcome.AlreadyStarted);
            }

            var costResolver = new AttackCostTransactionResolver(
                attacker.ResourceResolver,
                context.Definition.EnergyCost,
                preparation.Validation.Cost.Value.EffectCostModifier);

            bool BeginAuthorizedAttempt()
            {
                if (!costResolver.TryBegin())
                    return false;

                attacker.AbilityController.OnAttackStarted();

                return true;
            }

            bool substitutionAuthorized = false;

            if (context.RequestsTierSubstitution)
            {
                substitutionAuthorized =
                    attacker.AbilityResolver
                        .TryResolveAttackTierSubstitution(
                            BeginAuthorizedAttempt);

                if (!substitutionAuthorized)
                {
                    bool costRejected =
                        costResolver.State ==
                            AttackCostTransactionState.Rejected ||
                        costResolver.State ==
                            AttackCostTransactionState.Failed;

                    return Finish(
                        costRejected
                            ? AttackAttemptStartOutcome.CostRejected
                            : AttackAttemptStartOutcome
                                .TierSubstitutionRejected,
                        costResolver: costResolver);
                }
            }
            else if (!BeginAuthorizedAttempt())
            {
                return Finish(
                    AttackAttemptStartOutcome.CostRejected,
                    costResolver: costResolver);
            }

            AttackLinkEvaluation link =
                preparation.Validation.Link.Value;

            AccuracyRollEvaluation accuracy =
                accuracyResolver.Resolve(
                    context.Definition.Accuracy,
                    thresholdModifier,
                    link,
                    rollModifier);

            var execution = new AttackAttemptExecution(
                context,
                link,
                accuracy,
                costResolver,
                substitutionAuthorized);

            return Finish(
                AttackAttemptStartOutcome.Started,
                execution,
                costResolver);
        }

        private bool ValidateLiveContext(
            AttackChain chain,
            AttackContext context,
            out PlayerState attacker)
        {
            attacker = null;

            if (chain == null ||
                !chain.IsActive ||
                !chain.HasPendingAttempt ||
                !Match.IsActive ||
                !Match.IsResolving ||
                Match.CurrentPhase != MatchPhase.Attack ||
                !Match.HasCommittedAttackThisTurn)
            {
                return false;
            }

            if (context.SequenceId !=
                    Match.LastAttackCommitmentTurnNumber ||
                chain.SequenceId != context.SequenceId ||
                chain.AttackerId != context.AttackerId ||
                chain.DefenderId != context.DefenderId ||
                chain.TurnNumber != context.TurnNumber ||
                chain.RoundNumber != context.RoundNumber ||
                Match.TurnNumber != context.TurnNumber ||
                Match.RoundNumber != context.RoundNumber ||
                Match.ActivePlayerId != context.AttackerId ||
                chain.ResolvedAttemptCount != context.AttemptIndex ||
                chain.ActiveChainId != context.ChainId ||
                !ReferenceEquals(chain.Sequence, context.Sequence) ||
                !ReferenceEquals(
                    chain.CurrentSelection,
                    context.Selection))
            {
                return false;
            }

            if (!Match.TryGetPlayer(
                    context.AttackerId,
                    out attacker) ||
                !Match.TryGetPlayer(
                    context.DefenderId,
                    out PlayerState defender))
            {
                return false;
            }

            if (!attacker.IsActive ||
                !defender.IsActive ||
                attacker.IsDisposed ||
                defender.IsDisposed ||
                attacker.Cards.IsDisposed ||
                defender.Cards.IsDisposed ||
                attacker.Cards.Deck.IsDisposed ||
                defender.Cards.Deck.IsDisposed)
            {
                return false;
            }

            int cardId = context.Card.InstanceId;

            return Match.ZoneManager.TryGetZone(
                    cardId,
                    out CardZone zone) &&
                zone == CardZone.Resolving &&
                ReferenceEquals(
                    Match.ZoneManager.GetCard(cardId),
                    context.Card);
        }
    }
}