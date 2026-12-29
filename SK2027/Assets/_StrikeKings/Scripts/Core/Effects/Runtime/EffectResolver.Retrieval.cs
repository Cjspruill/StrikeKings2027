namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        internal EffectResolutionResult
            TryResolveFlightEffect(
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

            if (definition.Special !=
                    SpecialType.FightOrFlight ||
                definition.Choice !=
                    FightOrFlightChoice.Flight)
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

            isResolvingCardEffect = true;

            try
            {
                return ResolveFlightEffect(
                    sourcePlayerId,
                    owner,
                    definition);
            }
            finally
            {
                isResolvingCardEffect = false;
            }
        }

        private EffectResolutionResult ResolveFlightEffect(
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

            EffectSlotChangeOutcome slotOutcome =
                EffectSlotChangeOutcome.Rejected;

            bool CommitEffect()
            {
                slotOutcome =
                    owner.Effects.TryCommitImmediateEffect(
                        activationId,
                        sourcePlayerId,
                        definition);

                return slotOutcome !=
                    EffectSlotChangeOutcome.Rejected;
            }

            EffectCardTransferResult transferResult =
                owner.CardOperations
                    .TryResolveFlightRetrieval(
                        CommitEffect);

            if (slotOutcome ==
                EffectSlotChangeOutcome.Rejected)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .CardOperationRejected,
                    cardTransferResult: transferResult);
            }

            EffectResolutionOutcome outcome =
                transferResult.Success
                    ? EffectResolutionOutcome.Resolved
                    : EffectResolutionOutcome
                        .CardOperationInterrupted;

            return new EffectResolutionResult(
                outcome,
                slotOutcome,
                activationId: activationId,
                cardTransferResult: transferResult);
        }
    }
}