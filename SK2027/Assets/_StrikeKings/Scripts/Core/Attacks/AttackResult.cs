using System;

namespace StrikeKings.Core
{
    public sealed class AttackResult
    {
        public AttackContext Context { get; }

        public AttackLinkEvaluation Link { get; }

        public AttackContactEvaluation Contact { get; }

        public ResourceTransactionResult CostTransaction { get; }

        public AttackDamageResolutionResult Damage { get; }

        public FinisherQualificationEvaluation FinisherQualification
        {
            get;
        }

        public int EffectiveEnergyCost { get; }

        public int AttackerId => Context.AttackerId;

        public int DefenderId => Context.DefenderId;

        public int CardInstanceId => Context.Card.InstanceId;

        public AccuracyRollEvaluation Accuracy => Contact.Accuracy;

        public AttackContactType ContactType => Contact.ContactType;

        public bool IsContact => Contact.IsContact;

        public bool IsMiss => Contact.IsMiss;

        public bool IsBlocked => Contact.IsBlocked;

        public bool IsLinked => Link.IsLinked;

        public int EnergySpent => CostTransaction.EnergySpent;

        public bool EnergyPreserved =>
            EffectiveEnergyCost > 0 &&
            Contact.IsMiss &&
            EnergySpent == 0;

        public long CalculatedDamage =>
            Damage.Evaluation.FinalDamage;

        public int DurabilityLost => Damage.DurabilityLost;

        public bool DefeatPrevented => Damage.DefeatPrevented;

        public bool DefenderDefeated => Damage.DefeatFinalized;

        public bool IsFinisherQualified =>
            FinisherQualification.IsQualified;

        internal AttackResult(
            AttackContext context,
            AttackLinkEvaluation link,
            int effectiveEnergyCost,
            ResourceTransactionResult costTransaction,
            AttackContactEvaluation contact,
            AttackDamageResolutionResult damage,
            FinisherQualificationEvaluation finisherQualification)
        {
            Context = context ??
                throw new ArgumentNullException(nameof(context));

            ValidateLink(context, link);

            ValidateContact(context, link, contact);

            ValidateCost(
                context,
                effectiveEnergyCost,
                costTransaction,
                contact);

            ValidateDamage(context, contact, damage);

            ValidateFinisher(
                context,
                link,
                contact,
                finisherQualification);

            Link = link;
            EffectiveEnergyCost = effectiveEnergyCost;
            CostTransaction = costTransaction;
            Contact = contact;
            Damage = damage;
            FinisherQualification = finisherQualification;
        }

        private static void ValidateLink(
            AttackContext context,
            AttackLinkEvaluation link)
        {
            if (context.IsLinkedAttempt != link.IsLinked)
            {
                throw new ArgumentException(
                    "Link evaluation does not match attack context.",
                    nameof(link));
            }
        }

        private static void ValidateContact(
            AttackContext context,
            AttackLinkEvaluation link,
            AttackContactEvaluation contact)
        {
            if (contact.Accuracy == null ||
                (!contact.IsContact && !contact.IsMiss))
            {
                throw new ArgumentException(
                    "Attack requires a resolved contact evaluation.",
                    nameof(contact));
            }

            if (contact.Accuracy.Threshold.BaseThreshold !=
                context.Definition.Accuracy ||
                contact.Accuracy.Threshold.LinkModifier !=
                link.AccuracyThresholdModifier)
            {
                throw new ArgumentException(
                    "Accuracy evaluation does not match attack context.",
                    nameof(contact));
            }
        }

        private static void ValidateCost(
            AttackContext context,
            int effectiveEnergyCost,
            ResourceTransactionResult costTransaction,
            AttackContactEvaluation contact)
        {
            if (effectiveEnergyCost < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(effectiveEnergyCost));
            }

            bool isAttackCost =
                costTransaction.Type ==
                    ResourceTransactionType.AttackCost ||
                costTransaction.Type ==
                    ResourceTransactionType.EnergyExpenditure;

            if (!costTransaction.Success ||
                !isAttackCost ||
                costTransaction.OwnerId != context.AttackerId ||
                costTransaction.EnergyGained != 0 ||
                costTransaction.DurabilityLost != 0 ||
                costTransaction.DurabilityRecovered != 0 ||
                costTransaction.IsDefeated)
            {
                throw new ArgumentException(
                    "Attack requires valid cost transaction evidence.",
                    nameof(costTransaction));
            }

            bool costPaid =
                costTransaction.EnergySpent == effectiveEnergyCost;

            bool costPreserved =
                contact.IsMiss &&
                costTransaction.EnergySpent == 0;

            if (!costPaid && !costPreserved)
            {
                throw new ArgumentException(
                    "Energy expenditure does not match attack cost.",
                    nameof(costTransaction));
            }
        }

        private static void ValidateDamage(
            AttackContext context,
            AttackContactEvaluation contact,
            AttackDamageResolutionResult damage)
        {
            if (!damage.Success ||
                damage.DefenderId != context.DefenderId ||
                damage.Evaluation.ContactType != contact.ContactType ||
                damage.Evaluation.ReductionType !=
                    contact.DamageReductionType ||
                damage.Evaluation.Magnitude.BaseDamage !=
                    context.Definition.Damage)
            {
                throw new ArgumentException(
                    "Damage resolution does not match attack context.",
                    nameof(damage));
            }
        }

        private static void ValidateFinisher(
            AttackContext context,
            AttackLinkEvaluation link,
            AttackContactEvaluation contact,
            FinisherQualificationEvaluation finisher)
        {
            if (finisher.Outcome ==
                FinisherQualificationOutcome.InvalidContext)
            {
                throw new ArgumentException(
                    "Finisher evaluation requires valid attack context.",
                    nameof(finisher));
            }

            if (!finisher.IsQualified)
                return;

            if (!link.IsLinked ||
                !contact.IsContact ||
                !context.Definition.HasFinisher ||
                finisher.Finisher != context.Definition.FinisherType)
            {
                throw new ArgumentException(
                    "Finisher qualification does not match attack.",
                    nameof(finisher));
            }
        }
    }
}