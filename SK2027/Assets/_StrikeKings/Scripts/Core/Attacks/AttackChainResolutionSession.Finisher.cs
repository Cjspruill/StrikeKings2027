using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class AttackChainResolutionSession
    {
        private readonly Dictionary<int, AttackResult>
            finisherActivationClaims =
                new Dictionary<int, AttackResult>();

        private readonly Dictionary<int, FinisherEffectResolutionResult>
            finisherEffectResolutions =
                new Dictionary<int, FinisherEffectResolutionResult>();

        public bool IsCurrentFinisherActivationInProgress
        {
            get
            {
                if (CurrentAttackResult == null)
                    return false;

                int attemptIndex =
                    CurrentAttackResult.Context.AttemptIndex;

                return finisherActivationClaims
                           .ContainsKey(attemptIndex) &&
                       !finisherEffectResolutions
                           .ContainsKey(attemptIndex);
            }
        }

        public bool HasClaimedFinisherActivation(
            int attemptIndex)
        {
            return finisherActivationClaims
                .ContainsKey(attemptIndex);
        }

        public bool TryGetFinisherEffectResolution(
            int attemptIndex,
            out FinisherEffectResolutionResult result)
        {
            return finisherEffectResolutions.TryGetValue(
                attemptIndex,
                out result);
        }

        internal bool TryClaimFinisherActivation(
            AttackResult attack)
        {
            if (GameplayObserverMutationGuard.IsActive) return false;
            if (State !=
                    AttackChainResolutionState
                        .AwaitingFinalization ||
                attack == null ||
                !ReferenceEquals(
                    CurrentAttackResult,
                    attack) ||
                !attack.IsContact ||
                !attack.IsFinisherQualified ||
                attack.DefenderDefeated ||
                attack.Context.SequenceId !=
                    Chain.SequenceId ||
                attack.Context.AttemptIndex !=
                    Chain.ResolvedAttemptCount)
            {
                return false;
            }

            int attemptIndex =
                attack.Context.AttemptIndex;

            if (finisherActivationClaims.ContainsKey(
                attemptIndex))
            {
                return false;
            }

            finisherActivationClaims.Add(
                attemptIndex,
                attack);

            return true;
        }

        internal void RecordFinisherEffectResolution(
            AttackResult attack,
            FinisherEffectResolutionResult resolution)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (attack == null)
            {
                throw new ArgumentNullException(
                    nameof(attack));
            }

            int attemptIndex =
                attack.Context.AttemptIndex;

            if (!resolution.WasClaimed ||
                !resolution.Validation
                    .IsEligibleForResolution ||
                !ReferenceEquals(
                    resolution.Validation.Session,
                    this) ||
                !ReferenceEquals(
                    resolution.Attack,
                    attack) ||
                !finisherActivationClaims.TryGetValue(
                    attemptIndex,
                    out AttackResult claimedAttack) ||
                !ReferenceEquals(
                    claimedAttack,
                    attack) ||
                finisherEffectResolutions.ContainsKey(
                    attemptIndex))
            {
                throw new InvalidOperationException(
                    "Finisher resolution does not match " +
                    "an outstanding activation claim.");
            }

            finisherEffectResolutions.Add(
                attemptIndex,
                resolution);
        }
    }
}
