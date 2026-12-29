namespace StrikeKings.Core
{
    public sealed partial class PhaseManager
    {
        public int LastAttackCompletionTurnNumber
        {
            get;
            private set;
        }

        public AttackPhaseCompletionReason LastAttackCompletionReason
        {
            get;
            private set;
        }

        public bool IsCurrentTurnAttackPhaseCompleted =>
            Match.IsActive &&
            Match.TurnNumber > 0 &&
            LastAttackCompletionTurnNumber == Match.TurnNumber;

        public bool FailedNowOrNeverThisTurn =>
            IsCurrentTurnAttackPhaseCompleted &&
            LastAttackCompletionReason ==
                AttackPhaseCompletionReason.FailedNowOrNever;

        public bool CanCompleteAttackPhase(int playerId)
        {
            return !Match.HasCommittedAttackThisTurn &&
                   CanCompleteAttackPhaseCore(playerId);
        }

        internal bool CanCompleteAttackPhaseAfterOrdinarySequence(
            int playerId,
            AttackSequenceResolutionResult sequence)
        {
            if (!Match.HasCommittedOrdinaryAttackThisTurn ||
                 sequence == null ||
                !ReferenceEquals(sequence.Match, Match) ||
                sequence.AttackerId != playerId ||
                sequence.TurnNumber != Match.TurnNumber ||
                sequence.RoundNumber != Match.RoundNumber ||
                sequence.EndedByDefeat ||
                (!sequence.IsCompleted && !sequence.IsInterrupted) ||
                !sequence.Cleanup.Success ||
                !sequence.Cleanup.ResolutionReleased)
            {
                return false;
            }

            return CanCompleteAttackPhaseCore(playerId);
        }

        private bool CanCompleteAttackPhaseCore(int playerId)
        {
            if (!CanProcessOwnTurnPhase(
                    playerId,
                    MatchPhase.Attack))
            {
                return false;
            }

            if (LastAttackCompletionTurnNumber >= Match.TurnNumber)
                return false;

            if (Match.ActivePlayer.CardOperations
                    .LastResolvedTurnNumber != Match.TurnNumber)
            {
                return false;
            }

            if (HasUnresolvedCards())
                return false;

            return true;
        }

        internal bool TryCompleteAttackPhase(int playerId)
        {
            if (!CanCompleteAttackPhase(playerId))
                return false;

            return CompleteAttackPhase(
                playerId,
                AttackPhaseCompletionReason.Normal);
        }

        internal bool TryCompleteAttackPhaseAfterOrdinarySequence(
            int playerId,
            AttackSequenceResolutionResult sequence)
        {
            if (!CanCompleteAttackPhaseAfterOrdinarySequence(
                    playerId,
                    sequence))
            {
                return false;
            }

            return CompleteAttackPhase(
                playerId,
                AttackPhaseCompletionReason.Normal);
        }

        internal bool TryCompleteAttackPhaseAfterFailedNowOrNever(
       int playerId)
        {
            if (!CanCompleteAttackPhaseAfterFailedNowOrNever(playerId))
                return false;

            return CompleteAttackPhase(
                playerId,
                AttackPhaseCompletionReason.FailedNowOrNever);
        }

        private bool CompleteAttackPhase(
       int playerId,
       AttackPhaseCompletionReason reason)
        {
            if (!CanCompleteAttackPhaseCore(playerId))
                return false;

            if (!TryEnterCleanupPhaseWithEffects(
                playerId))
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
            return HasUnresolvedCards(Match.PlayerOne) ||
                   HasUnresolvedCards(Match.PlayerTwo);
        }

        private static bool HasUnresolvedCards(PlayerState player)
        {
            return player.GetZoneCount(CardZone.CommittedAttack) > 0 ||
                   player.GetZoneCount(CardZone.Resolving) > 0;
        }

        internal bool CanCompleteAttackPhaseAfterFailedNowOrNever(
     int playerId)
        {
            if (!Match.HasCommittedNowOrNeverThisTurn ||
                !CanCompleteAttackPhaseCore(playerId))
            {
                return false;
            }

            NowOrNeverFinalization finalization =
                Match.CurrentNowOrNeverFinalization;

            if (finalization == null ||
                finalization.PlayerId != playerId ||
                !finalization.Commitment.IsFinalized ||
                !ReferenceEquals(
                    finalization.Commitment.Finalization,
                    finalization))
            {
                return false;
            }

            if (!VictoryResolver.IsValidNowOrNeverCard(
                Match,
                Match.ActivePlayer,
                finalization.Commitment.Card))
            {
                return false;
            }

            if (finalization.WasAborted)
            {
                return finalization.Execution == null &&
                    !finalization.HasVictoryEvidence;
            }

            return VictoryResolver.CanResolveFailedNowOrNever(
                Match,
                finalization.VictoryEvidence);
        }
    }
}