using System;

namespace StrikeKings.Core
{
    public sealed partial class TurnManager
    {
        internal EffectResolver LifetimeEffects
        {
            get;
            private set;
        }

        internal void AttachEffectLifetimes(
            EffectResolver effects)
        {
            if (effects == null)
            {
                throw new ArgumentNullException(
                    nameof(effects));
            }

            if (!ReferenceEquals(
                effects.Match,
                Match))
            {
                throw new ArgumentException(
                    "Turn manager and EffectResolver must " +
                    "belong to the same match.",
                    nameof(effects));
            }

            if (LifetimeEffects != null &&
                !ReferenceEquals(
                    LifetimeEffects,
                    effects))
            {
                throw new InvalidOperationException(
                    "A different EffectResolver is " +
                    "already attached.");
            }

            LifetimeEffects = effects;
        }

        private bool TryBindCurrentTurnEffectLifetimes()
        {
            if (LifetimeEffects == null)
                return true;

            if (!LifetimeEffects
                .CanProcessActiveLifetimeTransition())
            {
                return false;
            }

            return LifetimeEffects.TryBindTurnStartEffects(
                Match.ActivePlayer.PlayerId,
                Match.TurnNumber,
                Match.RoundNumber);
        }

        private bool TryExpireOutgoingTurnEffectLifetimes(
            bool endsRound)
        {
            if (LifetimeEffects == null)
                return true;

            if (!LifetimeEffects
                .CanProcessActiveLifetimeTransition())
            {
                return false;
            }

            int playerId =
                Match.ActivePlayer.PlayerId;

            int turnNumber =
                Match.TurnNumber;

            int roundNumber =
                Match.RoundNumber;

            if (!LifetimeEffects.TryExpireBoundaryEffects(
                EffectExpirationBoundary.TurnEnd,
                playerId,
                turnNumber,
                roundNumber,
                out _,
                out _))
            {
                return false;
            }

            if (!endsRound)
                return true;

            if (!LifetimeEffects.TryExpireBoundaryEffects(
                EffectExpirationBoundary.RoundEnd,
                playerId,
                turnNumber,
                roundNumber,
                out _,
                out _))
            {
                throw new InvalidOperationException(
                    "Round-end expiration was rejected " +
                    "after successful turn-end expiration.");
            }

            return true;
        }
    }
}