namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private AttackChainFinalizationResult
            FinalizeAttackWithLiveFinisher(
                AttackChainResolutionSession session,
                AttackResult expectedAttack)
        {
            if (session == null ||
                expectedAttack == null ||
                session.State !=
                    AttackChainResolutionState
                        .AwaitingFinalization ||
                !ReferenceEquals(
                    session.CurrentAttackResult,
                    expectedAttack) ||
                !expectedAttack.IsFinisherQualified ||
                expectedAttack.DefenderDefeated)
            {
                return Attacks.TryFinalizeCurrentAttempt(
                    session,
                    expectedAttack);
            }

            TryGetFinisherEffectDefinition(
                expectedAttack.FinisherQualification.Finisher,
                out EffectData definition);

            FinisherAttackFinalizationResult resolution =
                FinisherEffects
                    .TryResolveFinisherAndFinalizeAttack(
                        session,
                        expectedAttack,
                        definition);

            if (resolution.AttackFinalization.HasValue)
            {
                return resolution.AttackFinalization.Value;
            }

            return new AttackChainFinalizationResult(
                session.State ==
                    AttackChainResolutionState
                        .AwaitingFinalization
                    ? AttackChainFinalizationOutcome
                        .FinalizationPending
                    : AttackChainFinalizationOutcome
                        .FinalizationFailed);
        }
    }
}