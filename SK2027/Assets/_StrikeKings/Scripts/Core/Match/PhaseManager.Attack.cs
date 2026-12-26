namespace StrikeKings.Core
{
    public sealed partial class PhaseManager
    {
        public int LastAttackCompletionTurnNumber
        {
            get;
            private set;
        }

        public AttackPhaseCompletionReason
            LastAttackCompletionReason
        {
            get;
            private set;
        }

        public bool IsCurrentTurnAttackPhaseCompleted =>
            Match.IsActive &&
            Match.TurnNumber > 0 &&
            LastAttackCompletionTurnNumber ==
                Match.TurnNumber;

        public bool FailedNowOrNeverThisTurn =>
            IsCurrentTurnAttackPhaseCompleted &&
            LastAttackCompletionReason ==
                AttackPhaseCompletionReason
                    .FailedNowOrNever;

        public bool CanCompleteAttackPhase(
            int playerId)
        {
            if (!CanProcessOwnTurnPhase(
                playerId,
                MatchPhase.Attack))
            {
                return false;
            }

            if (LastAttackCompletionTurnNumber >=
                Match.TurnNumber)
            {
                return false;
            }

            if (Match.ActivePlayer.CardOperations
                    .LastResolvedTurnNumber !=
                Match.TurnNumber)
            {
                return false;
            }

            if (HasUnresolvedCards())
                return false;

            return true;
        }

        internal bool TryCompleteAttackPhase(
            int playerId)
        {
            return CompleteAttackPhase(
                playerId,
                AttackPhaseCompletionReason.Normal);
        }

        internal bool TryCompleteAttackPhaseAfterFailedNowOrNever(
            int playerId)
        {
            return CompleteAttackPhase(
                playerId,
                AttackPhaseCompletionReason
                    .FailedNowOrNever);
        }

        private bool CompleteAttackPhase(
            int playerId,
            AttackPhaseCompletionReason reason)
        {
            if (!CanCompleteAttackPhase(playerId))
                return false;

            if (!Match.TryAdvancePhase(
                MatchPhase.Cleanup))
            {
                return false;
            }

            LastAttackCompletionTurnNumber =
                Match.TurnNumber;

            LastAttackCompletionReason = reason;

            return true;
        }

        private bool HasUnresolvedCards()
        {
            return HasUnresolvedCards(
                Match.PlayerOne) ||
                HasUnresolvedCards(
                    Match.PlayerTwo);
        }

        private static bool HasUnresolvedCards(
            PlayerState player)
        {
            return player.GetZoneCount(
                    CardZone.CommittedAttack) > 0 ||

                player.GetZoneCount(
                    CardZone.Resolving) > 0;
        }
    }
}