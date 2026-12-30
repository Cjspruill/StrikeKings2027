using System;

namespace StrikeKings.Core
{
    public sealed partial class AttackChainResolver
    {
        private readonly AttackAttemptPreparationResolver preparation;
        private readonly AttackAttemptExecutionResolver execution;
        private readonly AttackAttemptFinalizationResolver finalization;
        private readonly AttackSequenceCleanupResolver cleanup;

        // Trusted match-owned telemetry observes only successful resolver transitions.
        internal event Action<AttackChainResolutionSession> OnSequenceDeclared;
        internal event Action<AttackAttemptExecution> OnAttemptStarted;
        internal event Action<AttackResult> OnContactResolved;
        internal event Action<AttackChainResolutionSession> OnSequenceClosed;

        public MatchState Match => preparation.Match;

        public AttackChainResolutionSession ActiveSession
        {
            get;
            private set;
        }

        public AttackChainResolver(
            AttackAttemptPreparationResolver preparation,
            AttackAttemptExecutionResolver execution,
            AttackAttemptFinalizationResolver finalization,
            AttackSequenceCleanupResolver cleanup)
        {
            this.preparation = preparation ??
                throw new ArgumentNullException(nameof(preparation));

            this.execution = execution ??
                throw new ArgumentNullException(nameof(execution));

            this.finalization = finalization ??
                throw new ArgumentNullException(nameof(finalization));

            this.cleanup = cleanup ??
                throw new ArgumentNullException(nameof(cleanup));

            if (!ReferenceEquals(Match, execution.Match) ||
                !ReferenceEquals(Match, finalization.Match) ||
                !ReferenceEquals(Match, cleanup.Match))
            {
                throw new ArgumentException(
                    "All attack resolvers must share the same match.");
            }
        }

        internal bool TryCreateSession(
            AttackSequenceCommitmentResult commitment,
            out AttackChainResolutionSession session)
        {
            if (GameplayObserverMutationGuard.IsActive)
            {
                session = null;
                return false;
            }
            session = null;

            if (!commitment.Success ||
                !commitment.Validation.IsValid ||
                commitment.Chain == null)
            {
                return false;
            }

            if (ActiveSession != null &&
                (!ActiveSession.IsTerminal ||
                    ActiveSession.Chain.TurnNumber == Match.TurnNumber))
            {
                return false;
            }

            AttackChain chain = commitment.Chain;

            if (!Match.IsActive ||
                !Match.IsResolving ||
                Match.CurrentPhase != MatchPhase.Attack ||
                !Match.HasCommittedAttackThisTurn ||
                !chain.IsActive ||
                !chain.HasPendingAttempt ||
                chain.ResolvedAttemptCount != 0 ||
                chain.SequenceId !=
                    Match.LastAttackCommitmentTurnNumber ||
                chain.TurnNumber != Match.TurnNumber ||
                chain.RoundNumber != Match.RoundNumber ||
                chain.AttackerId != Match.ActivePlayerId ||
                commitment.Validation.AttackerId != chain.AttackerId ||
                commitment.Validation.DefenderId != chain.DefenderId)
            {
                return false;
            }

            session = new AttackChainResolutionSession(chain);

            ActiveSession = session;
            OnSequenceDeclared?.Invoke(session);

            return true;
        }

        internal AttackChainBeginAttemptResult TryBeginNextAttempt(
            AttackChainResolutionSession session,
            int effectCostModifier = 0,
            int thresholdModifier = 0,
            int effectRollModifier = 0,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return new AttackChainBeginAttemptResult(AttackChainBeginOutcome.InvalidState);
            if (!IsOwnedSession(session))
            {
                return new AttackChainBeginAttemptResult(
                    AttackChainBeginOutcome.InvalidSession);
            }

            if (session.State != AttackChainResolutionState.Ready)
            {
                return new AttackChainBeginAttemptResult(
                    AttackChainBeginOutcome.InvalidState);
            }

            session.State =
                AttackChainResolutionState.StartingAttempt;

            try
            {
                AttackAttemptPreparationResult prepared =
                    preparation.TryPrepare(
                        session.Chain,
                        effectCostModifier,
                        burnOutActive,
                        stunnedActive);

                session.CurrentPreparation = prepared;

                if (!prepared.Success)
                {
                    return InterruptFailedStart(
                        session,
                        prepared);
                }

                AttackAttemptStartResult started =
                    execution.TryBegin(
                        session.Chain,
                        prepared,
                        thresholdModifier,
                        effectRollModifier);

                if (!started.Success)
                {
                    return InterruptFailedStart(
                        session,
                        prepared,
                        started);
                }

                session.CurrentExecution = started.Execution;

                session.State =
                    AttackChainResolutionState.AwaitingContact;

                OnAttemptStarted?.Invoke(started.Execution);

                return new AttackChainBeginAttemptResult(
                    AttackChainBeginOutcome.AwaitingContact,
                    prepared,
                    started);
            }
            catch
            {
                session.State = AttackChainResolutionState.Failed;

                throw;
            }
        }

        private bool IsOwnedSession(
            AttackChainResolutionSession session)
        {
            return session != null &&
                ReferenceEquals(session, ActiveSession);
        }

        private AttackChainBeginAttemptResult InterruptFailedStart(
            AttackChainResolutionSession session,
            AttackAttemptPreparationResult prepared,
            AttackAttemptStartResult? started = null)
        {
            AttackSequenceTerminationReason reason;

            if (Match.PlayerOne.IsDefeated ||
                Match.PlayerTwo.IsDefeated)
            {
                reason = AttackSequenceTerminationReason.Defeat;
            }
            else if (
                prepared.Validation.Outcome ==
                    AttackValidationOutcome.InsufficientAttemptEnergy ||
                started?.CostAuthorization?.Outcome ==
                    AttackCostAuthorizationOutcome.InsufficientEnergy)
            {
                reason =
                    AttackSequenceTerminationReason.InsufficientEnergy;
            }
            else
            {
                reason =
                    AttackSequenceTerminationReason.AttemptRejected;
            }

            session.State = AttackChainResolutionState.CleaningUp;

            AttackSequenceCleanupResult cleanupResult =
                CleanupSession(session, reason);

            session.LastCleanup = cleanupResult;

            session.State = cleanupResult.Success
                ? AttackChainResolutionState.Interrupted
                : AttackChainResolutionState.Failed;

            return new AttackChainBeginAttemptResult(
                cleanupResult.Success
                    ? AttackChainBeginOutcome.Interrupted
                    : AttackChainBeginOutcome.CleanupFailed,
                prepared,
                started,
                cleanupResult);
        }
    }
}
