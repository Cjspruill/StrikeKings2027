using System;

namespace StrikeKings.Core
{
    public sealed partial class PhaseManager
    {
        private bool TryEnterAttackPhaseWithEffects(
            int playerId)
        {
            EffectResolver effects =
                TurnManager.LifetimeEffects;

            if (effects != null &&
                (!effects.CanProcessActiveLifetimeTransition() ||
                 Match.HasCommittedAttackThisTurn))
            {
                return false;
            }

            if (!Match.TryAdvancePhase(
                MatchPhase.Attack))
            {
                return false;
            }

            if (effects != null &&
                !effects.TryBindAttackPhaseEffects(
                    playerId,
                    Match.TurnNumber,
                    Match.RoundNumber))
            {
                throw new InvalidOperationException(
                    "Unable to bind effect lifetimes " +
                    "after entering the Attack phase.");
            }

            return true;
        }

        private bool TryEnterCleanupPhaseWithEffects(
            int playerId)
        {
            EffectResolver effects =
                TurnManager.LifetimeEffects;

            if (effects != null &&
                !effects.CanProcessActiveLifetimeTransition())
            {
                return false;
            }

            if (!Match.TryAdvancePhase(
                MatchPhase.Cleanup))
            {
                return false;
            }

            if (effects != null &&
                !effects.TryExpireBoundaryEffects(
                    EffectExpirationBoundary.AttackPhaseEnd,
                    playerId,
                    Match.TurnNumber,
                    Match.RoundNumber,
                    out _,
                    out _))
            {
                throw new InvalidOperationException(
                    "Unable to expire effect lifetimes " +
                    "after completing the Attack phase.");
            }

            return true;
        }
    }
}