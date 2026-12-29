namespace StrikeKings.Core
{
    public static class EffectExpirationEvaluator
    {
        public static bool ShouldExpire(
            EffectInstance effect,
            EffectExpirationContext context)
        {
            if (effect == null ||
                !effect.IsActive ||
                !context.IsValid)
            {
                return false;
            }

            if (context.TurnNumber <
                    effect.ActivationTurnNumber ||
                context.RoundNumber <
                    effect.ActivationRoundNumber)
            {
                return false;
            }

            if (context.Boundary ==
                EffectExpirationBoundary.MatchEnd)
            {
                return true;
            }

            switch (effect.Lifetime)
            {
                case EffectLifetime.CurrentAttackEnd:

                    return EvaluateCurrentAttack(
                        effect, context);

                case EffectLifetime.CurrentTurnEnd:

                    return MatchesOwnerBoundary(
                        effect,
                        context,
                        EffectExpirationBoundary.TurnEnd) &&
                        context.RoundNumber ==
                            effect.ActivationRoundNumber;

                case EffectLifetime.CurrentAttackPhaseEnd:

                    return MatchesOwnerBoundary(
                        effect,
                        context,
                        EffectExpirationBoundary.AttackPhaseEnd) &&
                        context.RoundNumber ==
                            effect.ActivationRoundNumber;

                case EffectLifetime
                    .NextEligibleOwnerAttackPhaseEnd:

                case EffectLifetime
                    .NextAffectedAttackPhaseEnd:

                    return MatchesOwnerBoundary(
                        effect,
                        context,
                        EffectExpirationBoundary.AttackPhaseEnd);

                case EffectLifetime.NextAffectedTurnEnd:

                    return MatchesOwnerBoundary(
                        effect,
                        context,
                        EffectExpirationBoundary.TurnEnd);

                case EffectLifetime.RoundEnd:

                    return context.Boundary ==
                            EffectExpirationBoundary.RoundEnd &&
                        context.RoundNumber ==
                            effect.ActivationRoundNumber;

                case EffectLifetime.ProtectedChainOrRoundEnd:

                    return EvaluateProtectedChain(
                        effect, context);

                default:

                    return false;
            }
        }

        private static bool MatchesOwnerBoundary(
            EffectInstance effect,
            EffectExpirationContext context,
            EffectExpirationBoundary expectedBoundary)
        {
            return context.Boundary == expectedBoundary &&
                   context.ActivePlayerId == effect.OwnerId &&
                   effect.BoundTurnNumber.HasValue &&
                   effect.BoundTurnNumber ==
                       context.TurnNumber;
        }

        private static bool EvaluateCurrentAttack(
            EffectInstance effect,
            EffectExpirationContext context)
        {
            if (context.RoundNumber !=
                    effect.ActivationRoundNumber ||
                context.TurnNumber !=
                    effect.ActivationTurnNumber ||
                context.ActivePlayerId == effect.OwnerId)
            {
                return false;
            }

            // Cleanup safeguard when an attack phase
            // terminates or is interrupted.
            if (context.Boundary ==
                EffectExpirationBoundary.AttackPhaseEnd)
            {
                return true;
            }

            return context.Boundary ==
                    EffectExpirationBoundary.AttackEnd &&
                   effect.BoundSequenceId.HasValue &&
                   effect.BoundAttemptIndex.HasValue &&
                   effect.BoundSequenceId ==
                       context.SequenceId &&
                   effect.BoundAttemptIndex ==
                       context.AttemptIndex;
        }

        private static bool EvaluateProtectedChain(
            EffectInstance effect,
            EffectExpirationContext context)
        {
            if (context.RoundNumber !=
                effect.ActivationRoundNumber)
            {
                return false;
            }

            if (context.Boundary ==
                EffectExpirationBoundary.RoundEnd)
            {
                return true;
            }

            if (!effect.HasProtectedChain ||
                context.ActivePlayerId == effect.OwnerId)
            {
                return false;
            }

            // A bound protected chain cannot survive
            // termination of its containing attack phase.
            if (context.Boundary ==
                EffectExpirationBoundary.AttackPhaseEnd)
            {
                return effect.BoundTurnNumber ==
                    context.TurnNumber;
            }

            if (context.Boundary !=
                EffectExpirationBoundary.ChainEnd)
            {
                return false;
            }

            return effect.MatchesProtectedChain(
                effect.OwnerId,
                context.TurnNumber,
                context.RoundNumber,
                context.SequenceId.Value,
                context.ChainId.Value);
        }
    }
}