namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        private bool isResolvingCardEffect;

        public bool IsResolvingCardEffect =>
            isResolvingCardEffect;

        private bool IsResolvingEffectOperation =>
            isResolvingResourceEffect ||
            isResolvingCardEffect;

        internal EffectResolutionResult
            TryResolveDrawEffect(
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

            if (definition.Special != SpecialType.DigDeep)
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

            if (Match.ActivePlayerId != ownerId)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .InvalidActivationContext);
            }

            isResolvingCardEffect = true;

            try
            {
                return ResolveDrawEffect(
                    sourcePlayerId,
                    owner,
                    definition);
            }
            finally
            {
                isResolvingCardEffect = false;
            }
        }

        private EffectResolutionResult ResolveDrawEffect(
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

            DrawSequenceResult drawResult =
                owner.CardOperations.TryResolveEffectDraw(
                    3,
                    CommitEffect);

            if (slotOutcome ==
                EffectSlotChangeOutcome.Rejected)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .CardOperationRejected,
                    drawResult: drawResult);
            }

            EffectResolutionOutcome outcome =
                drawResult.TransactionRejected
                    ? EffectResolutionOutcome
                        .CardOperationInterrupted
                    : EffectResolutionOutcome.Resolved;

            return new EffectResolutionResult(
                outcome,
                slotOutcome,
                activationId: activationId,
                drawResult: drawResult);
        }
    }
}