using System;

namespace StrikeKings.Core
{
    // Immutable freshness information supplied by the trusted command
    // boundary. MatchId is a session identity, not a gameplay RNG seed.
    // DecisionVersion identifies an authority-issued decision snapshot.
    public readonly struct GameCommandContext : IEquatable<GameCommandContext>
    {
        public Guid MatchId { get; }
        public int TurnNumber { get; }
        public int RoundNumber { get; }
        public MatchPhase Phase { get; }
        public long DecisionVersion { get; }

        public bool IsValid =>
            MatchId != Guid.Empty &&
            TurnNumber > 0 &&
            RoundNumber > 0 &&
            RoundNumber <= TurnNumber &&
            IsPlayablePhase(Phase) &&
            DecisionVersion > 0;

        public GameCommandContext(
            Guid matchId,
            int turnNumber,
            int roundNumber,
            MatchPhase phase,
            long decisionVersion)
        {
            if (matchId == Guid.Empty)
                throw new ArgumentException("Match identity is required.", nameof(matchId));
            if (turnNumber <= 0)
                throw new ArgumentOutOfRangeException(nameof(turnNumber));
            if (roundNumber <= 0 || roundNumber > turnNumber)
                throw new ArgumentOutOfRangeException(nameof(roundNumber));
            if (!IsPlayablePhase(phase))
                throw new ArgumentOutOfRangeException(nameof(phase));
            if (decisionVersion <= 0)
                throw new ArgumentOutOfRangeException(nameof(decisionVersion));

            MatchId = matchId;
            TurnNumber = turnNumber;
            RoundNumber = roundNumber;
            Phase = phase;
            DecisionVersion = decisionVersion;
        }

        private static bool IsPlayablePhase(MatchPhase phase)
        {
            return phase == MatchPhase.BeginDraw ||
                   phase == MatchPhase.EnergyPlacement ||
                   phase == MatchPhase.Attack ||
                   phase == MatchPhase.Cleanup ||
                   phase == MatchPhase.End;
        }

        public bool Equals(GameCommandContext other)
        {
            return MatchId == other.MatchId &&
                   TurnNumber == other.TurnNumber &&
                   RoundNumber == other.RoundNumber &&
                   Phase == other.Phase &&
                   DecisionVersion == other.DecisionVersion;
        }

        public override bool Equals(object obj)
        {
            return obj is GameCommandContext other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = MatchId.GetHashCode();
                hash = (hash * 397) ^ TurnNumber;
                hash = (hash * 397) ^ RoundNumber;
                hash = (hash * 397) ^ (int)Phase;
                return (hash * 397) ^ DecisionVersion.GetHashCode();
            }
        }

        public static bool operator ==(GameCommandContext left, GameCommandContext right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(GameCommandContext left, GameCommandContext right)
        {
            return !left.Equals(right);
        }
    }
}
