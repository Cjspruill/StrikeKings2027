using System;

namespace StrikeKings.Core
{
    internal sealed class ReactionOpportunityContext
    {
        public MatchState Match { get; }

        public int AuthorizedPlayerId { get; }

        public int TurnNumber { get; }

        public int RoundNumber { get; }

        public MatchPhase Phase { get; }

        public int? ActivePlayerId { get; }

        public SpecialActivationTiming Timing { get; }

        public AttackChainResolutionSession Session { get; }

        public int? AttemptIndex { get; }

        public AttackAttemptExecution Execution { get; }

        public AttackResult Attack { get; }

        public int? SequenceId { get; }

        public bool IsLiveAttack =>
            Session != null;

        internal ReactionOpportunityContext(
            MatchState match,
            int authorizedPlayerId,
            SpecialActivationTiming timing,
            AttackChainResolutionSession session = null,
            int? attemptIndex = null,
            AttackAttemptExecution execution = null,
            AttackResult attack = null)
        {
            Match = match ??
                throw new ArgumentNullException(
                    nameof(match));

            if (authorizedPlayerId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(authorizedPlayerId));
            }

            ValidateContext(
                timing,
                session,
                attemptIndex,
                execution,
                attack);

            AuthorizedPlayerId = authorizedPlayerId;

            TurnNumber = match.TurnNumber;
            RoundNumber = match.RoundNumber;
            Phase = match.CurrentPhase;
            ActivePlayerId = match.ActivePlayerId;

            Timing = timing;

            Session = session;
            AttemptIndex = attemptIndex;
            Execution = execution;
            Attack = attack;

            SequenceId = session?.Chain?.SequenceId;
        }

        internal bool MatchesCurrentMatch(
            MatchState match)
        {
            return ReferenceEquals(Match, match) &&
                   match.IsActive &&
                   TurnNumber == match.TurnNumber &&
                   RoundNumber == match.RoundNumber &&
                   Phase == match.CurrentPhase &&
                   ActivePlayerId == match.ActivePlayerId;
        }

        internal bool MatchesWindow(
            ReactionWindow window)
        {
            return window != null &&
                   AuthorizedPlayerId ==
                       window.AuthorizedPlayerId &&
                   TurnNumber == window.TurnNumber &&
                   RoundNumber == window.RoundNumber &&
                   Timing == window.Timing &&
                   SequenceId == window.SequenceId &&
                   AttemptIndex == window.AttemptIndex;
        }

        private static void ValidateContext(
            SpecialActivationTiming timing,
            AttackChainResolutionSession session,
            int? attemptIndex,
            AttackAttemptExecution execution,
            AttackResult attack)
        {
            switch (timing)
            {
                case SpecialActivationTiming.OwnTurnOpenPhase:
                case SpecialActivationTiming.OpponentBeforeCommitment:

                    if (session != null ||
                        attemptIndex.HasValue ||
                        execution != null ||
                        attack != null)
                    {
                        throw new ArgumentException(
                            "Open-phase reactions cannot contain " +
                            "live attack evidence.");
                    }

                    return;

                case SpecialActivationTiming.BeforeOwnAttackAttempt:

                    ValidateSession(
                        session,
                        attemptIndex);

                    if (execution != null ||
                        attack != null)
                    {
                        throw new ArgumentException(
                            "Pre-attempt reactions cannot contain " +
                            "resolved attack evidence.");
                    }

                    return;

                case SpecialActivationTiming.IncomingAttackBeforeDamage:

                    ValidateSession(
                        session,
                        attemptIndex);

                    if (execution == null ||
                        attack != null)
                    {
                        throw new ArgumentException(
                            "Before-damage reactions require " +
                            "execution evidence only.");
                    }

                    return;

                case SpecialActivationTiming.AfterIncomingAttackDamage:

                    ValidateSession(
                        session,
                        attemptIndex);

                    if (execution == null ||
                        attack == null)
                    {
                        throw new ArgumentException(
                            "After-damage reactions require " +
                            "execution and result evidence.");
                    }

                    return;

                default:

                    throw new ArgumentOutOfRangeException(
                        nameof(timing));
            }
        }

        private static void ValidateSession(
            AttackChainResolutionSession session,
            int? attemptIndex)
        {
            if (session == null ||
                session.Chain == null ||
                !attemptIndex.HasValue ||
                attemptIndex.Value < 0)
            {
                throw new ArgumentException(
                    "A live reaction requires valid " +
                    "session and attempt identity.");
            }
        }
    }
}