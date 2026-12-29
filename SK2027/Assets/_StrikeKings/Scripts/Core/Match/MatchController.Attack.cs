namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        public bool CanCompleteAttackPhase(int playerId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
                return false;

            if (Match.HasCommittedAttackThisTurn)
            {
                return PhaseManager
                    .CanCompleteAttackPhaseAfterOrdinarySequence(
                        playerId,
                        Attacks.LatestSequenceResult);
            }

            return PhaseManager.CanCompleteAttackPhase(playerId);
        }

        public PhaseCompletionCommandResult CompleteAttackPhase(
            int playerId)
        {
            return ExecutePhaseCompletion(
                playerId,
                TryCompleteNormalAttackPhase,
                ReactionDispatchAction.CompleteAttack);
        }

        private bool TryCompleteNormalAttackPhase(int playerId)
        {
            if (Match.HasCommittedAttackThisTurn)
            {
                return PhaseManager
                    .TryCompleteAttackPhaseAfterOrdinarySequence(
                        playerId,
                        Attacks.LatestSequenceResult);
            }

            return PhaseManager.TryCompleteAttackPhase(playerId);
        }

        internal PhaseCompletionCommandResult
            CompleteAttackPhaseAfterFailedNowOrNever(
                int playerId,
                NowOrNeverVictoryEvidence evidence)
        {
            return ExecutePhaseCompletion(
                playerId,
                id =>
                {
                    if (evidence == null ||
                        evidence.PlayerId != id ||
                        !evidence.HasValidDice ||
                        evidence.HasMatchingDice)
                    {
                        return false;
                    }

                    if (!PhaseManager
                        .CanCompleteAttackPhaseAfterFailedNowOrNever(
                            id))
                    {
                        return false;
                    }

                    VictoryResolutionResult validation =
                        VictoryResolver.ResolveNowOrNeverVictory(
                            evidence);

                    if (validation.Outcome !=
                        VictoryResolutionOutcome.NoVictory)
                    {
                        return false;
                    }

                    return PhaseManager
                        .TryCompleteAttackPhaseAfterFailedNowOrNever(
                            id);
                });
        }

        private PhaseCompletionCommandResult CompleteCleanedAttackPhase(
            AttackChainResolutionSession session)
        {
            AttackSequenceResolutionResult sequence =
                session.SequenceResult;

            if (sequence == null || sequence.EndedByDefeat)
                return null;

            MatchPhase phaseBefore = Match.CurrentPhase;
            int turnBefore = Match.TurnNumber;

            bool completed =
                ReferenceEquals(Attacks.ActiveSession, session) &&
                TryCompleteNormalAttackPhase(sequence.AttackerId);

            return new PhaseCompletionCommandResult(
                sequence.AttackerId,
                completed
                    ? MatchCommandOutcome.Completed
                    : MatchCommandOutcome.PhaseRejected,
                phaseBefore,
                Match.CurrentPhase,
                turnBefore,
                Match.TurnNumber);
        }
    }
}
