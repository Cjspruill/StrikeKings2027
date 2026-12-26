using System;

namespace StrikeKings.Core
{
    public static class AttackLinkEvaluator
    {
        public static AttackLinkEvaluation Evaluate(
            AttackChain chain,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            if (chain == null)
            {
                throw new ArgumentNullException(
                    nameof(chain));
            }

            if (!chain.HasPendingAttempt)
            {
                return new AttackLinkEvaluation(
                    AttackLinkOutcome.NoPendingAttempt);
            }

            if (chain.ResolvedAttemptCount == 0)
            {
                return new AttackLinkEvaluation(
                    AttackLinkOutcome.FirstAttempt);
            }

            if (!chain.HasLinkCandidate)
            {
                return new AttackLinkEvaluation(
                    AttackLinkOutcome.ChainUnavailable);
            }

            if (stunnedActive)
            {
                return new AttackLinkEvaluation(
                    AttackLinkOutcome.Stunned);
            }

            if (burnOutActive)
            {
                return new AttackLinkEvaluation(
                    AttackLinkOutcome.BurnOutLink);
            }

            if (IsStandardTransition(
                chain.PreviousChainContactTier,
                chain.CurrentSelection.AssignedTier))
            {
                return new AttackLinkEvaluation(
                    AttackLinkOutcome.StandardLink);
            }

            return new AttackLinkEvaluation(
                AttackLinkOutcome.TierMismatch);
        }

        public static bool IsStandardTransition(
            AttackTier previousTier,
            AttackTier currentTier)
        {
            return
                (previousTier == AttackTier.Tier1 &&
                 currentTier == AttackTier.Tier2) ||

                (previousTier == AttackTier.Tier2 &&
                 currentTier == AttackTier.Tier3);
        }
    }
}