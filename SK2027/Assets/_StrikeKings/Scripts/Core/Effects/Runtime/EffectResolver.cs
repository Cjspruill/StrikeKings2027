using System;

namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        private readonly EffectActivationIdAllocator allocator;

        public MatchState Match { get; }

        public EffectResolver(MatchState match)
        {
            Match = match ??
                throw new ArgumentNullException(
                    nameof(match));

            allocator = new EffectActivationIdAllocator();
        }

        internal EffectResolutionResult
            TryResolvePersistentEffect(
                int sourcePlayerId,
                int ownerId,
                EffectData definition,
                int expectedTurnNumber,
                int expectedRoundNumber)
        {
            if (IsResolvingEffectOperation)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .ResolutionInProgress);
            }

            EffectResolutionOutcome validation =
                ValidateResolutionContext(
                    sourcePlayerId,
                    ownerId,
                    definition,
                    expectedTurnNumber,
                    expectedRoundNumber,
                    out PlayerState owner);

            if (validation != EffectResolutionOutcome.None)
            {
                return new EffectResolutionResult(validation);
            }

            if (RequiresSpecializedResolution(definition))
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .RequiresSpecializedResolution);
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
                ownerId,
                definition,
                Match.TurnNumber,
                Match.RoundNumber);

            if (instance.Lifetime ==
                    EffectLifetime.NextEligibleOwnerAttackPhaseEnd &&
                Match.ActivePlayerId == ownerId &&
                Match.CurrentPhase == MatchPhase.Attack)
            {
                if (!instance.TryBindLifetimeTurn(
                    ownerId,
                    Match.TurnNumber))
                {
                    return new EffectResolutionResult(
                        EffectResolutionOutcome
                            .InvalidActivationContext);
                }
            }

            EffectSlotChangeOutcome slotOutcome =
                owner.Effects.TryApplyEffect(instance);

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

        private EffectResolutionOutcome
            ValidateResolutionContext(
                int sourcePlayerId,
                int ownerId,
                EffectData definition,
                int expectedTurnNumber,
                int expectedRoundNumber,
                out PlayerState owner)
        {
            owner = null;

            if (!Match.IsActive ||
                !IsParticipantAvailable(Match.PlayerOne) ||
                !IsParticipantAvailable(Match.PlayerTwo))
            {
                return EffectResolutionOutcome.InvalidMatch;
            }

            if (expectedTurnNumber != Match.TurnNumber ||
                expectedRoundNumber != Match.RoundNumber)
            {
                return EffectResolutionOutcome.StaleContext;
            }

            if (!Match.TryGetPlayer(
                    sourcePlayerId, out _) ||
                !Match.TryGetPlayer(
                    ownerId, out owner))
            {
                return EffectResolutionOutcome.InvalidParticipants;
            }

            if (definition == null ||
                !definition.IsValidDefinition)
            {
                return EffectResolutionOutcome.InvalidDefinition;
            }

            if (definition.Group == EffectGroup.Special)
            {
                if (!Match.TryAuthorizeSpecialReactionEffect(
                        this, definition))
                {
                    return EffectResolutionOutcome
                        .ReactionAuthorityRequired;
                }

                if (sourcePlayerId != ownerId)
                {
                    return EffectResolutionOutcome
                        .InvalidParticipants;
                }

                if (!ValidateSpecialPhase(
                    ownerId,
                    definition.Lifetime))
                {
                    return EffectResolutionOutcome
                        .InvalidActivationContext;
                }
            }
            else if (definition.Group == EffectGroup.Finisher)
            {
                if (sourcePlayerId == ownerId)
                {
                    return EffectResolutionOutcome
                        .InvalidParticipants;
                }

                if (!Match.IsResolving ||
                    !Match.HasCommittedOrdinaryAttackThisTurn ||
                    Match.CurrentPhase != MatchPhase.Attack ||
                    Match.ActivePlayerId != sourcePlayerId)
                {
                    return EffectResolutionOutcome
                        .InvalidActivationContext;
                }
            }

            return EffectResolutionOutcome.None;
        }

        private bool ValidateSpecialPhase(
            int ownerId,
            EffectLifetime lifetime)
        {
            switch (lifetime)
            {
                case EffectLifetime.CurrentTurnEnd:

                    return Match.ActivePlayerId == ownerId &&
                        (
                            Match.CurrentPhase ==
                                MatchPhase.BeginDraw ||
                            Match.CurrentPhase ==
                                MatchPhase.EnergyPlacement
                        );

                case EffectLifetime.CurrentAttackPhaseEnd:

                    return Match.ActivePlayerId == ownerId &&
                           Match.CurrentPhase ==
                               MatchPhase.Attack;

                default:

                    return true;
            }
        }

        private static bool RequiresSpecializedResolution(
            EffectData definition)
        {
            return definition.IsImmediate ||
                   definition.Lifetime ==
                       EffectLifetime.CurrentAttackEnd ||
                   definition.Special ==
                       SpecialType.SideStep ||
                   definition.Special ==
                       SpecialType.AdrenalineRush;
        }

        private static bool IsParticipantAvailable(
            PlayerState player)
        {
            return player != null &&
                   !player.IsDisposed &&
                   player.IsActive &&
                   !player.Effects.IsDisposed;
        }
    }
}