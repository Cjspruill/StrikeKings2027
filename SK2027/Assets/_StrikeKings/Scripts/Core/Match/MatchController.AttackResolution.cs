using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private MatchCommandOutcome? GetAttackResolutionCommandBlockReason(
            AttackChainResolutionSession session)
        {
            if (IsDisposed ||
                IsInitializingMatch ||
                !Match.IsActive)
            {
                return MatchCommandOutcome.InvalidContext;
            }

            if (isExecutingCommand ||
                Attacks.IsDeclaringSequence ||
                Attacks.IsExecutingAttemptOperation)
            {
                return MatchCommandOutcome.CommandInProgress;
            }

            if (HasPendingVictory)
            {
                return MatchCommandOutcome.PendingVictory;
            }

            if (!Match.IsResolving ||
                session == null ||
                !ReferenceEquals(Attacks.ActiveSession, session) ||
                session.IsTerminal)
            {
                return MatchCommandOutcome.InvalidContext;
            }

            if (Match.CurrentPhase != MatchPhase.Attack ||
                session.Chain.TurnNumber != Match.TurnNumber ||
                session.Chain.RoundNumber != Match.RoundNumber ||
                session.Chain.AttackerId != Match.ActivePlayerId ||
               !Match.HasCommittedOrdinaryAttackThisTurn)
            {
                return MatchCommandOutcome.PhaseRejected;
            }

            return null;
        }

        private AttackResolutionCommandResult<T>
     ExecuteAttackResolutionCommand<T>(
         AttackChainResolutionSession session,
         Func<T> execute,
         Func<T, bool> isSuccessful)
     where T : struct
        {
            AttackChainResolutionState? stateBefore =
                session?.State;

            MatchCommandOutcome? blockReason =
                GetAttackResolutionCommandBlockReason(session);

            if (blockReason.HasValue)
            {
                return new AttackResolutionCommandResult<T>(
                    blockReason.Value,
                    stateBefore,
                    session?.State,
                    Match.IsResolving);
            }

            isExecutingCommand = true;

            try
            {
                T result = execute();

                MatchCommandOutcome outcome =
                    isSuccessful(result)
                        ? MatchCommandOutcome.Completed
                        : MatchCommandOutcome.PhaseRejected;

                ResourceVictoryCommandResult resourceVictory =
       ResolveCleanedAttackVictory(session);

                PhaseCompletionCommandResult phaseCompletion = null;

                if (resourceVictory != null)
                {
                    outcome = resourceVictory.IsMatchCompleted
                        ? MatchCommandOutcome.MatchCompleted
                        : MatchCommandOutcome.VictoryResolutionRejected;
                }
                else
                {
                    phaseCompletion = CompleteCleanedAttackPhase(session);

                    if (phaseCompletion != null && !phaseCompletion.Success)
                    {
                        outcome = MatchCommandOutcome.PhaseRejected;
                    }
                }

                return new AttackResolutionCommandResult<T>(
                    outcome,
                    stateBefore,
                    session.State,
                    Match.IsResolving,
                    result,
                    session.SequenceResult,
                    resourceVictory,
                    phaseCompletion);

                return new AttackResolutionCommandResult<T>(
                    outcome,
                    stateBefore,
                    session.State,
                    Match.IsResolving,
                    result,
                    session.SequenceResult,
                    resourceVictory);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }

        internal AttackResolutionCommandResult<AttackChainBeginAttemptResult>
            BeginAttackAttempt(
                AttackChainResolutionSession session,
                int expectedAttemptIndex,
                int effectCostModifier = 0,
                int thresholdModifier = 0,
                int effectRollModifier = 0,
                bool burnOutActive = false,
                bool stunnedActive = false)
        {
            return ExecuteAttackResolutionCommand(
                session,
                () => Attacks.TryBeginNextAttempt(
                    session,
                    expectedAttemptIndex,
                    effectCostModifier,
                    thresholdModifier,
                    effectRollModifier,
                    burnOutActive,
                    stunnedActive),
                result => result.Success);
        }

        internal AttackResolutionCommandResult<AttackChainContactResult>
            ResolveAttackContact(
                AttackChainResolutionSession session,
                AttackAttemptExecution expectedExecution,
                AttackDefenseReaction defenseReaction =
                    AttackDefenseReaction.None,
                int effectDamageModifier = 0,
                bool halveDamage = false,
                bool authorizedBiteDown = false)
        {
            return ExecuteAttackResolutionCommand(
                session,
                () => Attacks.TryResolveContact(
                    session,
                    expectedExecution,
                    defenseReaction,
                    effectDamageModifier,
                    halveDamage,
                    authorizedBiteDown),
                result => result.Success);
        }

        internal AttackResolutionCommandResult<AttackChainFinalizationResult>
            FinalizeAttackAttempt(
                AttackChainResolutionSession session,
                AttackResult expectedAttack)
        {
            return ExecuteAttackResolutionCommand(
                session,
                () => Attacks.TryFinalizeCurrentAttempt(
                    session,
                    expectedAttack),
                result => result.Success);
        }

        internal AttackResolutionCommandResult<AttackChainInterruptionResult>
            InterruptAttackSequence(
                AttackChainResolutionSession session,
                int expectedResolvedAttemptCount)
        {
            return ExecuteAttackResolutionCommand(
                session,
                () => Attacks.TryInterruptSequence(
                    session,
                    expectedResolvedAttemptCount),
                result => result.Success);
        }
    }
}