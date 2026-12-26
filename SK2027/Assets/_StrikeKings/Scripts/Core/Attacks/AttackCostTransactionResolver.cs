using System;

namespace StrikeKings.Core
{
    public sealed class AttackCostTransactionResolver
    {
        private readonly ResourceTransactionResolver resources;
        private readonly int baseCost;
        private readonly int effectCostModifier;

        public int OwnerId => resources.OwnerId;

        public AttackCostTransactionState State { get; private set; }

        public AttackCostAuthorization Authorization
        {
            get;
            private set;
        }

        public ResourceTransactionResult? Transaction
        {
            get;
            private set;
        }

        public bool IsPaymentFinalized =>
            State == AttackCostTransactionState.Completed;

        internal AttackCostTransactionResolver(
            ResourceTransactionResolver resources,
            int baseCost,
            int effectCostModifier = 0)
        {
            this.resources = resources ??
                throw new ArgumentNullException(nameof(resources));

            if (baseCost < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(baseCost));
            }

            this.baseCost = baseCost;
            this.effectCostModifier = effectCostModifier;

            State = AttackCostTransactionState.NotStarted;
        }

        internal bool TryBegin()
        {
            if (State != AttackCostTransactionState.NotStarted)
                return false;

            var cost = AttackEnergyCostEvaluator.Evaluate(
                baseCost,
                resources.AvailableEnergy,
                resources.OrdinaryAttackEnergyCostModifier,
                effectCostModifier);

            Authorization =
                AttackCostAuthorizationEvaluator.Evaluate(
                    cost,
                    resources.IsActive,
                    resources.PreservesEnergyOnOrdinaryAttackMiss);

            if (!Authorization.IsAuthorized)
            {
                State = AttackCostTransactionState.Rejected;
                return false;
            }

            if (Authorization.RequiresDeferredPayment)
            {
                State = AttackCostTransactionState.AwaitingContact;
                return true;
            }

            return Commit(
                () => resources.TryCommitOrdinaryAttackCost(
                    Authorization.AuthorizedCost.Value));
        }

        internal bool TryCompleteDeferredPayment(
            AttackContactType contactType)
        {
            if (State != AttackCostTransactionState.AwaitingContact)
                return false;

            var payment =
                AttackCostAuthorizationEvaluator.EvaluateDeferredPayment(
                    Authorization,
                    contactType);

            if (!payment.IsValid)
                return false;

            if (payment.ShouldPreserve)
            {
                return Commit(
                    () => resources
                        .TryRecordAuthorizedAttackCostPreservation(
                            contactType));
            }

            return Commit(
                () => resources.TryCommitOrdinaryAttackCost(
                    payment.AmountToSpend.Value));
        }

        private bool Commit(
            Func<ResourceTransactionResult> operation)
        {
            State = AttackCostTransactionState.Resolving;

            try
            {
                Transaction = operation();

                State = Transaction.Value.Success
                    ? AttackCostTransactionState.Completed
                    : AttackCostTransactionState.Failed;

                return Transaction.Value.Success;
            }
            catch
            {
                State = AttackCostTransactionState.Failed;
                throw;
            }
        }
    }
}