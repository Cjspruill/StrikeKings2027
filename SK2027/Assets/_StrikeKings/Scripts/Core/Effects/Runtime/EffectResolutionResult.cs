namespace StrikeKings.Core
{
    public readonly struct EffectResolutionResult
    {
        public EffectResolutionOutcome Outcome { get; }

        public EffectSlotChangeOutcome SlotOutcome { get; }

        public EffectInstance Instance { get; }

        public int? ActivationId { get; }

        public ResourceTransactionResult? ResourceTransaction
        {
            get;
        }

        public DrawSequenceResult DrawResult { get; }

        public EffectCardTransferResult CardTransferResult
        {
            get;
        }

        public bool Success =>
            Outcome == EffectResolutionOutcome.Resolved;

        public bool HasCommittedActivation =>
            ActivationId.HasValue &&
            SlotOutcome != EffectSlotChangeOutcome.Rejected;

        public bool RequiresDeckExhaustionVictory =>
            DrawResult != null &&
            DrawResult.IsDefeated;

        internal EffectResolutionResult(
            EffectResolutionOutcome outcome,
            EffectSlotChangeOutcome slotOutcome =
                EffectSlotChangeOutcome.Rejected,
            EffectInstance instance = null,
            int? activationId = null,
            ResourceTransactionResult?
                resourceTransaction = null,
            DrawSequenceResult drawResult = null,
            EffectCardTransferResult cardTransferResult = null)
        {
            Outcome = outcome;

            SlotOutcome = slotOutcome;

            Instance = instance;

            ActivationId =
                activationId ?? instance?.InstanceId;

            ResourceTransaction = resourceTransaction;

            DrawResult = drawResult;

            CardTransferResult = cardTransferResult;
        }
    }
}