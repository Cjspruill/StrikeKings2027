namespace StrikeKings.Core
{
    public sealed partial class FinisherEffectResolver
    {
        private bool isFinalizingFinisherAttack;

        public bool IsFinalizingFinisherAttack =>
            isFinalizingFinisherAttack;

        internal FinisherAttackFinalizationResult
            TryResolveFinisherAndFinalizeAttack(
                AttackChainResolutionSession session,
                AttackResult attack,
                EffectData definition = null)
        {
            if (isResolvingFinisher ||
                isFinalizingFinisherAttack)
            {
                return new FinisherAttackFinalizationResult(
                    FinisherAttackFinalizationOutcome
                        .ResolutionInProgress);
            }

            isFinalizingFinisherAttack = true;

            try
            {
                return FinalizeAttackWithFinisherCore(
                    session,
                    attack,
                    definition);
            }
            finally
            {
                isFinalizingFinisherAttack = false;
            }
        }

        private FinisherAttackFinalizationResult
            FinalizeAttackWithFinisherCore(
                AttackChainResolutionSession session,
                AttackResult attack,
                EffectData definition)
        {
            FinisherActivationValidationResult validation =
                ValidateFinisherActivation(
                    session,
                    attack,
                    definition);

            if (validation.Outcome ==
                FinisherActivationValidationOutcome
                    .ResolutionInProgress)
            {
                return new FinisherAttackFinalizationResult(
                    FinisherAttackFinalizationOutcome
                        .ResolutionInProgress,
                    validation);
            }

            if (!CanContinueFinisherFinalization(
                validation.Outcome))
            {
                return new FinisherAttackFinalizationResult(
                    FinisherAttackFinalizationOutcome
                        .ValidationRejected,
                    validation);
            }

            FinisherEffectResolutionResult? resolved = null;

            int attemptIndex =
                attack.Context.AttemptIndex;

            if (session.HasClaimedFinisherActivation(
                attemptIndex))
            {
                // A previously claimed activation must
                // never be executed again.

                if (!session.TryGetFinisherEffectResolution(
                    attemptIndex,
                    out FinisherEffectResolutionResult recorded))
                {
                    return new FinisherAttackFinalizationResult(
                        FinisherAttackFinalizationOutcome
                            .FinisherResolutionPending,
                        validation);
                }

                if (!ReferenceEquals(
                        recorded.Attack,
                        attack) ||
                    !ReferenceEquals(
                        recorded.Validation.Session,
                        session))
                {
                    return new FinisherAttackFinalizationResult(
                        FinisherAttackFinalizationOutcome
                            .ValidationRejected,
                        validation);
                }

                resolved = recorded;

                validation = recorded.Validation;
            }
            else if (validation.IsEligibleForResolution)
            {
                resolved =
                    TryResolveFinisherEffect(
                        session,
                        attack,
                        definition);

                if (!resolved.Value.WasClaimed)
                {
                    return new FinisherAttackFinalizationResult(
                        FinisherAttackFinalizationOutcome
                            .FinisherResolutionRejected,
                        validation,
                        resolved);
                }
            }
            else if (!CanSkipFinisher(
                validation.Outcome))
            {
                // Invalid effect definitions may be
                // corrected before finalization.

                return new FinisherAttackFinalizationResult(
                    FinisherAttackFinalizationOutcome
                        .ValidationRejected,
                    validation);
            }

            AttackChainFinalizationResult finalized =
                attacks.TryFinalizeCurrentAttempt(
                    session,
                    attack);

            if (!finalized.Success)
            {
                return new FinisherAttackFinalizationResult(
                    FinisherAttackFinalizationOutcome
                        .AttackFinalizationRejected,
                    validation,
                    resolved,
                    finalized);
            }

            FinisherAttackFinalizationOutcome outcome;

            if (!resolved.HasValue)
            {
                outcome =
                    FinisherAttackFinalizationOutcome
                        .FinalizedWithoutFinisher;
            }
            else if (resolved.Value.Success)
            {
                outcome =
                    FinisherAttackFinalizationOutcome
                        .Finalized;
            }
            else
            {
                outcome =
                    FinisherAttackFinalizationOutcome
                        .FinalizedWithUnsuccessfulFinisher;
            }

            return new FinisherAttackFinalizationResult(
                outcome,
                validation,
                resolved,
                finalized);
        }

        private static bool CanContinueFinisherFinalization(
            FinisherActivationValidationOutcome outcome)
        {
            return outcome ==
                       FinisherActivationValidationOutcome
                           .EligibleForResolution ||

                   outcome ==
                       FinisherActivationValidationOutcome
                           .InvalidDefinition ||

                   CanSkipFinisher(outcome);
        }

        private static bool CanSkipFinisher(
            FinisherActivationValidationOutcome outcome)
        {
            return outcome ==
                       FinisherActivationValidationOutcome
                           .NoFinisher ||

                   outcome ==
                       FinisherActivationValidationOutcome
                           .NotQualified ||

                   outcome ==
                       FinisherActivationValidationOutcome
                           .DefenderDefeated;
        }
    }
}