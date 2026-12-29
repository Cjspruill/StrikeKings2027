using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private void ProcessAttackEffectBoundaries<T>(
            AttackChainResolutionSession session,
            T operation)
            where T : struct
        {
            if (operation is AttackChainBeginAttemptResult begun &&
                begun.Preparation.HasValue &&
                begun.Preparation.Value.ClosedPreviousChain &&
                (begun.Success || begun.SequenceInterrupted))
            {
                if (!Effects.TryExpireChainClosedDuringPreparation(
                    session,
                    out _))
                {
                    throw new InvalidOperationException(
                        "Unable to expire effects belonging " +
                        "to the previously closed chain.");
                }
            }

            if (operation is AttackChainFinalizationResult finalized &&
                finalized.Success)
            {
                if (!Effects.TryExpireFinalizedAttackEffects(
                    session,
                    finalized.Attack,
                    out _,
                    out _))
                {
                    throw new InvalidOperationException(
                        "Unable to expire finalized " +
                        "attack effects.");
                }
            }

            if (session.SequenceResult != null)
            {
                if (!Effects.TryExpireDiscardedAttemptEffects(
                    session,
                    out _))
                {
                    throw new InvalidOperationException(
                        "Unable to expire effects belonging " +
                        "to a discarded attack attempt.");
                }

                if (!Effects.TryExpireSequenceCleanupEffects(
                    session,
                    session.SequenceResult,
                    out _))
                {
                    throw new InvalidOperationException(
                        "Unable to expire attack " +
                        "sequence cleanup effects.");
                }
            }
        }
    }
}