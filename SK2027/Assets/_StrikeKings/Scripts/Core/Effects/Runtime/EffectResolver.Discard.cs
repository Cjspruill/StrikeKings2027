using System;

namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        private readonly RandomService randomness;

        internal EffectResolver(
            MatchState match,
            AttackController attacks,
            RandomService randomness)
            : this(match, attacks)
        {
            this.randomness = randomness ??
                throw new ArgumentNullException(
                    nameof(randomness));
        }

        internal static EffectResolver CreateForMatch(
     MatchController controller)
        {
            if (controller == null)
            {
                throw new ArgumentNullException(
                    nameof(controller));
            }

            return controller.Effects;
        }


        internal EffectResolutionResult
            TryResolveDazedEffect(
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
                    EffectResolutionOutcome
                        .InvalidDefinition);
            }

            if (definition.Group != EffectGroup.Finisher ||
                definition.Finisher != FinisherType.Dazed ||
                !definition.IsImmediate)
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
                return new EffectResolutionResult(validation);
            }

            if (randomness == null)
            {
                return new EffectResolutionResult(
                    EffectResolutionOutcome
                        .InvalidActivationContext);
            }

            isResolvingCardEffect = true;

            try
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
                    owner.CardOperations.TryResolveDazedDiscard(
                        randomness,
                        CommitEffect);

                if (slotOutcome ==
                    EffectSlotChangeOutcome.Rejected)
                {
                    return new EffectResolutionResult(
                        EffectResolutionOutcome
                            .CardOperationRejected,
                        cardTransferResult: transferResult);
                }

                return new EffectResolutionResult(
                    transferResult.Success

                        ? EffectResolutionOutcome.Resolved

                        : EffectResolutionOutcome
                            .CardOperationInterrupted,

                    slotOutcome,
                    activationId: activationId,
                    cardTransferResult: transferResult);
            }
            finally
            {
                isResolvingCardEffect = false;
            }
        }
    }
}