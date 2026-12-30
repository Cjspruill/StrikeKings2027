namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        private bool isResolvingResourceEffect;

        public bool IsResolvingResourceEffect =>
            isResolvingResourceEffect;

        internal EffectResolutionResult
            TryResolveResourceEffect(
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

            if (definition == null ||
           !definition.IsValidDefinition)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome.InvalidDefinition);
            }

            if (!IsSupportedResourceEffect(definition))
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .RequiresSpecializedResolution);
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
                return new EffectResolutionResult(
                    validation);
            }

            isResolvingResourceEffect = true;

            try
            {
                return ResolveResourceEffect(
                    sourcePlayerId,
                    owner,
                    definition);
            }
            finally
            {
                isResolvingResourceEffect = false;
            }
        }

        private EffectResolutionResult
            ResolveResourceEffect(
                int sourcePlayerId,
                PlayerState owner,
                EffectData definition)
        {
            if (!allocator.TryAllocate(
                out int activationId))
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .ActivationIdExhausted);
            }

            EffectInstance instance = null;

            if (definition.Special ==
                SpecialType.AdrenalineRush)
            {
                instance = new EffectInstance(
                    activationId,
                    sourcePlayerId,
                    owner.PlayerId,
                    definition,
                    Match.TurnNumber,
                    Match.RoundNumber);

                if (Match.ActivePlayerId == owner.PlayerId &&
                    Match.CurrentPhase == MatchPhase.Attack)
                {
                    if (!instance.TryBindLifetimeTurn(
                        owner.PlayerId,
                        Match.TurnNumber))
                    {
                        return new EffectResolutionResult(
                            EffectResolutionOutcome
                                .InvalidActivationContext);
                    }
                }
            }

            EffectSlotChangeOutcome slotOutcome =
                EffectSlotChangeOutcome.Rejected;

            bool CommitEffect()
            {
                slotOutcome = instance != null
                    ? owner.Effects.TryApplyEffect(instance)
                    : owner.Effects.TryCommitImmediateEffect(
                        activationId,
                        sourcePlayerId,
                        definition);

                return slotOutcome !=
                    EffectSlotChangeOutcome.Rejected;
            }

            ResourceTransactionResult transaction;

            if (definition.Finisher ==
                FinisherType.Winded)
            {
                transaction =
                    owner.ResourceResolver
                        .TryResolveEffectEnergyDiscard(
                            2,
                            CommitEffect);
            }
            else
            {
                int recoveryAmount =
                    definition.Special ==
                        SpecialType.AdrenalineRush
                        ? 10
                        : 5;

                transaction =
                    owner.ResourceResolver
                        .TryResolveEffectRecovery(
                            recoveryAmount,
                            CommitEffect);
            }

            if (!transaction.Success)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .ResourceTransactionRejected,
                    slotOutcome,
                    resourceTransaction: transaction);
            }

            // Adrenaline Rush has both recovery and a later one-use damage bonus.
            if (instance != null)
                owner.Effects.RecordGameplayEffectTrigger(instance);

            return new EffectResolutionResult(
                EffectResolutionOutcome.Resolved,
                slotOutcome,
                instance,
                activationId,
                transaction);
        }

        private static bool IsSupportedResourceEffect(
            EffectData definition)
        {
            return definition.Special ==
                       SpecialType.SecondWind ||
                   definition.Special ==
                       SpecialType.AdrenalineRush ||
                   definition.Finisher ==
                       FinisherType.Winded;
        }
    }
}
