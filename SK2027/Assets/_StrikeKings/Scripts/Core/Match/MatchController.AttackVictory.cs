namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private ResourceVictoryCommandResult ResolveCleanedAttackVictory(
            AttackChainResolutionSession session)
        {
            AttackSequenceResolutionResult sequence =
                session.SequenceResult;

            if (sequence == null || !sequence.EndedByDefeat)
                return null;

            AttackResult finalAttack =
                sequence.LastFinalizedAttack;

            if (finalAttack == null ||
                !finalAttack.DefenderDefeated ||
                finalAttack.DefenderId != sequence.DefenderId ||
                !finalAttack.Damage.Transaction.HasValue)
            {
                return RejectMissingAttackVictoryEvidence();
            }

            ResourceTransactionResult transaction =
                finalAttack.Damage.Transaction.Value;

            if (!transaction.Success ||
                !transaction.IsDefeated ||
                transaction.DefeatPrevented ||
                transaction.Type != ResourceTransactionType.Damage ||
                transaction.OwnerId != sequence.DefenderId)
            {
                return RejectMissingAttackVictoryEvidence();
            }

            if (!Match.TryGetPlayer(
                    sequence.DefenderId,
                    out PlayerState defender))
            {
                return RejectMissingAttackVictoryEvidence();
            }

            return DispatchResourceVictory(
                defender,
                transaction);
        }

        private ResourceVictoryCommandResult
            RejectMissingAttackVictoryEvidence()
        {
            int? affectedPlayerId = null;

            if (Match.PlayerOne.IsDefeated &&
                !Match.PlayerTwo.IsDefeated)
            {
                affectedPlayerId = Match.PlayerOne.PlayerId;
            }
            else if (Match.PlayerTwo.IsDefeated &&
                     !Match.PlayerOne.IsDefeated)
            {
                affectedPlayerId = Match.PlayerTwo.PlayerId;
            }

            return new ResourceVictoryCommandResult(
                affectedPlayerId,
                MatchCommandOutcome.VictoryResolutionRejected,
                victoryResult: new VictoryResolutionResult(
                    VictoryResolutionOutcome.InvalidEvidence));
        }
    }
}