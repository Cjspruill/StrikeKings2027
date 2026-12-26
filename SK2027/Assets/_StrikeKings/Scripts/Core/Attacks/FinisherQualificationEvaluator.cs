using System;

namespace StrikeKings.Core
{
    public static class FinisherQualificationEvaluator
    {
        public static FinisherQualificationEvaluation Evaluate(
            AttackChain chain,
            AttackContext context,
            AttackLinkEvaluation link,
            AttackContactType contactType,
            bool tierSubstitutionAuthorized = false)
        {
            if (chain == null)
            {
                throw new ArgumentNullException(
                    nameof(chain));
            }

            if (context == null)
            {
                throw new ArgumentNullException(
                    nameof(context));
            }

            FinisherType finisher =
                context.Definition.FinisherType;

            FinisherQualificationEvaluation Finish(
                FinisherQualificationOutcome outcome)
            {
                return new FinisherQualificationEvaluation(
                    outcome,
                    finisher);
            }

            if (!MatchesCurrentAttempt(
                chain, context, link))
            {
                return Finish(
                    FinisherQualificationOutcome.InvalidContext);
            }

            if (!IsValidContactType(contactType))
            {
                return Finish(
                    FinisherQualificationOutcome.InvalidContact);
            }

            if (!context.Definition.HasFinisher)
            {
                return Finish(
                    FinisherQualificationOutcome.NoFinisher);
            }

            if (contactType != AttackContactType.Contact &&
                contactType != AttackContactType.Blocked)
            {
                return Finish(
                    FinisherQualificationOutcome.NoContact);
            }

            if (!link.IsLinked)
            {
                return Finish(
                    FinisherQualificationOutcome.NoLink);
            }

            bool requiresSubstitution =
                !context.Definition.IsEligibleForTier(
                    context.AssignedTier);

            bool validSubstitution =
                requiresSubstitution &&
                context.RequestsTierSubstitution &&
                tierSubstitutionAuthorized &&
                context.IsLastAttempt;

            if (requiresSubstitution &&
                !validSubstitution)
            {
                return Finish(
                    FinisherQualificationOutcome.UnauthorizedTier);
            }

            if (link.IsBurnOutLink)
            {
                return Finish(
                    FinisherQualificationOutcome.BurnOutQualified);
            }

            if (validSubstitution)
            {
                return Finish(
                    FinisherQualificationOutcome.CreatureQualified);
            }

            if (IsCompleteStandardChain(chain, context))
            {
                return Finish(
                    FinisherQualificationOutcome.StandardQualified);
            }

            return Finish(
                FinisherQualificationOutcome
                    .IncompleteStandardChain);
        }

        private static bool MatchesCurrentAttempt(
            AttackChain chain,
            AttackContext context,
            AttackLinkEvaluation link)
        {
            return chain.HasPendingAttempt &&

                chain.SequenceId == context.SequenceId &&
                chain.AttackerId == context.AttackerId &&
                chain.DefenderId == context.DefenderId &&

                chain.TurnNumber == context.TurnNumber &&
                chain.RoundNumber == context.RoundNumber &&

                ReferenceEquals(
                    chain.Sequence,
                    context.Sequence) &&

                chain.ResolvedAttemptCount ==
                    context.AttemptIndex &&

                chain.ActiveChainId == context.ChainId &&

                context.IsLinkedAttempt == link.IsLinked &&

                chain.HasLinkCandidate == link.IsLinked;
        }

        private static bool IsCompleteStandardChain(
            AttackChain chain,
            AttackContext context)
        {
            return context.IsLastAttempt &&
                context.AttemptNumber == 3 &&
                chain.ChainContactCount == 2 &&

                context.Sequence.Selections[0]
                    .AssignedTier == AttackTier.Tier1 &&

                context.Sequence.Selections[1]
                    .AssignedTier == AttackTier.Tier2 &&

                context.AssignedTier == AttackTier.Tier3;
        }

        private static bool IsValidContactType(
            AttackContactType contactType)
        {
            return contactType == AttackContactType.Contact ||
                contactType == AttackContactType.Blocked ||
                contactType == AttackContactType.Miss ||
                contactType == AttackContactType.ForcedMiss;
        }
    }
}