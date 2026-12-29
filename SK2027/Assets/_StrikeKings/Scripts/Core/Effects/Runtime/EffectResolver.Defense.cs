using System;

namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        private readonly AttackController attacks;

        public EffectResolver(
            MatchState match,
            AttackController attacks)
            : this(match)
        {
            this.attacks = attacks ??
                throw new ArgumentNullException(
                    nameof(attacks));

            if (!ReferenceEquals(
                Match, attacks.Match))
            {
                throw new ArgumentException(
                    "Attack and Effect resolvers must " +
                    "belong to the same match.",
                    nameof(attacks));
            }
        }

        internal EffectResolutionResult
            TryResolveDefenseEffect(
                int sourcePlayerId,
                EffectData definition,
                AttackChainResolutionSession expectedSession,
                AttackAttemptExecution expectedExecution)
        {
            if (IsResolvingEffectOperation)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .ResolutionInProgress);
            }

            if (!Match.IsActive)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome.InvalidMatch);
            }

            if (!TryGetLiveDefenseContext(
                expectedSession,
                expectedExecution,
                out AttackContext context))
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .InvalidActivationContext);
            }

            if (definition == null ||
                !definition.IsValidDefinition)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome.InvalidDefinition);
            }

            if (!IsSupportedDefense(definition))
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .RequiresSpecializedResolution);
            }

            EffectResolutionOutcome validation =
                ValidateResolutionContext(
                    sourcePlayerId,
                    context.DefenderId,
                    definition,
                    context.TurnNumber,
                    context.RoundNumber,
                    out PlayerState defender);

            if (validation != EffectResolutionOutcome.None)
            {
                return new EffectResolutionResult(
                    validation);
            }

            if (!allocator.TryAllocate(
                out int activationId))
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .ActivationIdExhausted);
            }

            var instance = new EffectInstance(
                activationId,
                sourcePlayerId,
                context.DefenderId,
                definition,
                context.TurnNumber,
                context.RoundNumber);

            if (!instance.TryBindCurrentAttack(
                context.DefenderId,
                context.TurnNumber,
                context.SequenceId,
                context.AttemptIndex))
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .InvalidActivationContext);
            }

            EffectSlotChangeOutcome slotOutcome =
                defender.Effects.TryApplyEffect(instance);

            if (slotOutcome ==
                EffectSlotChangeOutcome.Rejected)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome.SlotRejected);
            }

            return new EffectResolutionResult(
                EffectResolutionOutcome.Resolved,
                slotOutcome,
                instance);
        }

        private bool TryGetLiveDefenseContext(
            AttackChainResolutionSession session,
            AttackAttemptExecution execution,
            out AttackContext context)
        {
            context = null;

            if (attacks == null ||
                attacks.IsDeclaringSequence ||
                attacks.IsExecutingAttemptOperation ||
                !Match.IsActive ||
                !Match.IsResolving ||
                !Match.HasCommittedOrdinaryAttackThisTurn ||
                Match.CurrentPhase != MatchPhase.Attack ||
                session == null ||
                execution == null)
            {
                return false;
            }

            if (!ReferenceEquals(
                    attacks.ActiveSession, session) ||
                session.State !=
                    AttackChainResolutionState.AwaitingContact ||
                !ReferenceEquals(
                    session.CurrentExecution, execution) ||
                execution.CompletionClaimed ||
                execution.Accuracy == null ||
                !execution.Accuracy.IsSuccessful)
            {
                return false;
            }

            AttackContext candidate = execution.Context;

            if (candidate == null ||
                candidate.TurnNumber != Match.TurnNumber ||
                candidate.RoundNumber != Match.RoundNumber ||
                candidate.AttackerId != Match.ActivePlayerId ||
                candidate.AttackerId != session.Chain.AttackerId ||
                candidate.DefenderId != session.Chain.DefenderId ||
                candidate.SequenceId != session.Chain.SequenceId ||
                candidate.AttemptIndex !=
                    session.Chain.ResolvedAttemptCount)
            {
                return false;
            }

            if (!Match.ZoneManager.IsRegistered(
                    candidate.Card.InstanceId) ||
                !ReferenceEquals(
                    Match.ZoneManager.GetCard(
                        candidate.Card.InstanceId),
                    candidate.Card) ||
                Match.ZoneManager.GetZone(
                    candidate.Card.InstanceId) !=
                        CardZone.Resolving)
            {
                return false;
            }

            context = candidate;

            return true;
        }

        private static bool IsSupportedDefense(
            EffectData definition)
        {
            if (definition.Group != EffectGroup.Special)
                return false;

            return definition.Special switch
            {
                SpecialType.Evade => true,
                SpecialType.Block => true,
                SpecialType.PerfectBlock => true,
                SpecialType.SideStep => true,

                _ => false
            };
        }
    }
}