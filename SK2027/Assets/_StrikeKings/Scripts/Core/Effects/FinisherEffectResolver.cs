using System;

namespace StrikeKings.Core
{
    public sealed partial class FinisherEffectResolver
    {
        private readonly EffectResolver effects;

        private readonly AttackController attacks;

        public MatchState Match =>
            effects.Match;

        internal FinisherEffectResolver(
            EffectResolver effects)
        {
            this.effects = effects ??
                throw new ArgumentNullException(
                    nameof(effects));

            attacks = effects.BoundAttackController ??
                throw new ArgumentException(
                    "Finisher resolution requires an " +
                    "attack-bound EffectResolver.",
                    nameof(effects));
        }

        internal FinisherActivationValidationResult
            ValidateFinisherActivation(
                AttackChainResolutionSession expectedSession,
                AttackResult expectedAttack,
                EffectData definition)
        {
            FinisherActivationValidationResult Finish(
                FinisherActivationValidationOutcome outcome)
            {
                return new FinisherActivationValidationResult(
                    outcome,
                    expectedSession,
                    expectedAttack,
                    definition);
            }

            if (!Match.IsActive ||
                !Match.IsResolving ||
                Match.CurrentPhase != MatchPhase.Attack ||
                !Match.HasCommittedOrdinaryAttackThisTurn)
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .InvalidMatchContext);
            }

            if (attacks.IsDeclaringSequence ||
                attacks.IsExecutingAttemptOperation ||
                effects.IsResolvingResourceEffect ||
                effects.IsResolvingCardEffect ||
                Match.ZoneManager.IsPublishingChanges ||
                Match.PlayerOne.ResourceResolver
                    .IsResolvingTransaction ||
                Match.PlayerTwo.ResourceResolver
                    .IsResolvingTransaction)
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .ResolutionInProgress);
            }

            if (expectedSession == null ||
                !ReferenceEquals(
                    attacks.ActiveSession,
                    expectedSession))
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .InvalidSession);
            }

            if (expectedSession.State !=
                AttackChainResolutionState
                    .AwaitingFinalization)
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .InvalidAttackState);
            }

            if (!HasCurrentFinisherAttackEvidence(
                expectedSession,
                expectedAttack))
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .InvalidAttackEvidence);
            }

            AttackContext context =
                expectedAttack.Context;

            if (!HasValidFinisherAttackCard(context))
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .InvalidCardZone);
            }

            int resolvingCardCount =
                Match.PlayerOne.GetZoneCount(
                    CardZone.Resolving) +

                Match.PlayerTwo.GetZoneCount(
                    CardZone.Resolving);

            if (resolvingCardCount != 1)
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .OtherResolutionPending);
            }

            if (!Match.TryGetPlayer(
                    context.AttackerId,
                    out PlayerState attacker) ||
                !Match.TryGetPlayer(
                    context.DefenderId,
                    out PlayerState defender) ||
                attacker.IsDisposed ||
                defender.IsDisposed ||
                attacker.Effects.IsDisposed ||
                defender.Effects.IsDisposed ||
                !attacker.IsActive)
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .InvalidParticipants);
            }

            if (!context.Definition.HasFinisher)
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .NoFinisher);
            }

            if (!expectedAttack.IsContact ||
                !expectedAttack.IsFinisherQualified ||
                expectedAttack.FinisherQualification.Finisher !=
                    context.Definition.FinisherType)
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .NotQualified);
            }

            if (expectedAttack.DefenderDefeated ||
                defender.IsDefeated)
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .DefenderDefeated);
            }

            if (!defender.IsActive)
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .InvalidParticipants);
            }

            if (!MatchesFinisherEffectDefinition(
                expectedAttack,
                definition))
            {
                return Finish(
                    FinisherActivationValidationOutcome
                        .InvalidDefinition);
            }

            return Finish(
                FinisherActivationValidationOutcome
                    .EligibleForResolution);
        }

        private bool HasCurrentFinisherAttackEvidence(
            AttackChainResolutionSession session,
            AttackResult attack)
        {
            if (attack == null ||
                !ReferenceEquals(
                    session.CurrentAttackResult,
                    attack) ||
                !session.CurrentResolution.HasValue ||
                !session.CurrentResolution.Value.Success ||
                !ReferenceEquals(
                    session.CurrentResolution.Value.Result,
                    attack))
            {
                return false;
            }

            AttackAttemptExecution execution =
                session.CurrentExecution;

            AttackContext context =
                attack.Context;

            AttackChain chain =
                session.Chain;

            if (execution == null ||
                !execution.CompletionClaimed ||
                !ReferenceEquals(
                    execution.Context,
                    context) ||
                !chain.IsActive ||
                !chain.HasPendingAttempt)
            {
                return false;
            }

            return context.TurnNumber ==
                       Match.TurnNumber &&

                   context.RoundNumber ==
                       Match.RoundNumber &&

                   context.SequenceId ==
                       Match.LastAttackCommitmentTurnNumber &&

                   context.AttackerId ==
                       Match.ActivePlayerId &&

                   context.AttackerId ==
                       chain.AttackerId &&

                   context.DefenderId ==
                       chain.DefenderId &&

                   context.SequenceId ==
                       chain.SequenceId &&

                   context.TurnNumber ==
                       chain.TurnNumber &&

                   context.RoundNumber ==
                       chain.RoundNumber &&

                   context.AttemptIndex ==
                       chain.ResolvedAttemptCount &&

                   context.ChainId ==
                       chain.ActiveChainId &&

                   ReferenceEquals(
                       context.Sequence,
                       chain.Sequence) &&

                   ReferenceEquals(
                       context.Selection,
                       chain.CurrentSelection);
        }

        private bool HasValidFinisherAttackCard(
            AttackContext context)
        {
            CardInstance card =
                context.Card;

            if (card == null ||
                card.CardType != CardType.Attack ||
                card.OwnerId != context.AttackerId ||
                !ReferenceEquals(
                    card.Definition,
                    context.Definition))
            {
                return false;
            }

            return Match.ZoneManager.TryGetZone(
                       card.InstanceId,
                       out CardZone zone) &&
                   zone == CardZone.Resolving &&
                   ReferenceEquals(
                       Match.ZoneManager.GetCard(
                           card.InstanceId),
                       card);
        }

        private static bool MatchesFinisherEffectDefinition(
            AttackResult attack,
            EffectData definition)
        {
            return definition != null &&
                   definition.IsValidDefinition &&
                   definition.Group ==
                       EffectGroup.Finisher &&
                   definition.Finisher ==
                       attack.FinisherQualification.Finisher;
        }

        private EffectResolutionResult ResolveFinisherDefinition(
    AttackResult attack,
    EffectData definition)
        {
            int sourcePlayerId = attack.AttackerId;

            int ownerId = attack.DefenderId;

            int turnNumber = attack.Context.TurnNumber;

            int roundNumber = attack.Context.RoundNumber;

            switch (definition.Finisher)
            {
                case FinisherType.Dazed:

                    return effects.TryResolveDazedEffect(
                        sourcePlayerId,
                        ownerId,
                        definition,
                        turnNumber,
                        roundNumber);

                case FinisherType.Winded:

                    return effects.TryResolveResourceEffect(
                        sourcePlayerId,
                        ownerId,
                        definition,
                        turnNumber,
                        roundNumber);

                default:

                    return effects.TryResolvePersistentEffect(
                        sourcePlayerId,
                        ownerId,
                        definition,
                        turnNumber,
                        roundNumber);
            }
        }
    }
}