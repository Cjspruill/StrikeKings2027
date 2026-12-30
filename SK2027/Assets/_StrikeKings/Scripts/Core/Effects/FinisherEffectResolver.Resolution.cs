namespace StrikeKings.Core
{
    public sealed partial class FinisherEffectResolver
    {
        private bool isResolvingFinisher;

        public bool IsResolvingFinisher =>
            isResolvingFinisher;

        internal FinisherEffectResolutionResult
            TryResolveFinisherEffect(
                AttackChainResolutionSession session,
                AttackResult attack,
                EffectData definition)
        {
            if (isResolvingFinisher)
            {
                return new FinisherEffectResolutionResult(
                    FinisherEffectResolutionOutcome
                        .ResolutionInProgress);
            }

            FinisherActivationValidationResult validation =
                ValidateFinisherActivation(
                    session,
                    attack,
                    definition);

            if (!validation.IsEligibleForResolution)
            {
                return new FinisherEffectResolutionResult(
                    FinisherEffectResolutionOutcome
                        .ValidationRejected,
                    validation);
            }

            int attemptIndex =
                attack.Context.AttemptIndex;

            if (session.HasClaimedFinisherActivation(
                attemptIndex))
            {
                return new FinisherEffectResolutionResult(
                    FinisherEffectResolutionOutcome
                        .AlreadyClaimed,
                    validation);
            }

            if (!session.TryClaimFinisherActivation(attack))
            {
                return new FinisherEffectResolutionResult(
                    FinisherEffectResolutionOutcome
                        .ClaimRejected,
                    validation);
            }

            isResolvingFinisher = true;

            try
            {
                EffectResolutionResult resolution;

                try
                {
                    resolution = Match.GetPlayer(attack.DefenderId).Effects
                        .WithGameplaySourceCard(
                            attack.Context.Card,
                            () => ResolveFinisherDefinition(attack, definition));
                }
                catch
                {
                    session.RecordFinisherEffectResolution(
                        attack,
                        new FinisherEffectResolutionResult(
                            FinisherEffectResolutionOutcome
                                .ExecutionFailed,
                            validation));

                    throw;
                }

                FinisherEffectResolutionOutcome outcome;

                if (resolution.Success)
                {
                    outcome =
                        FinisherEffectResolutionOutcome.Resolved;
                }
                else if (resolution.HasCommittedActivation)
                {
                    outcome =
                        FinisherEffectResolutionOutcome
                            .EffectInterrupted;
                }
                else
                {
                    outcome =
                        FinisherEffectResolutionOutcome
                            .EffectRejected;
                }

                var result =
                    new FinisherEffectResolutionResult(
                        outcome,
                        validation,
                        resolution);

                session.RecordFinisherEffectResolution(
                    attack,
                    result);

                return result;
            }
            finally
            {
                isResolvingFinisher = false;
            }
        }
    }
}
