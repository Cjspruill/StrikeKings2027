namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        public bool CanCompleteAttackPhase(int playerId)
        {
            if (GetPhaseCommandBlockReason().HasValue)
                return false;

            return PhaseManager.CanCompleteAttackPhase(
                playerId);
        }

        public PhaseCompletionCommandResult CompleteAttackPhase(
            int playerId)
        {
            return ExecutePhaseCompletion(
                playerId,
                PhaseManager.TryCompleteAttackPhase);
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

                    if (!PhaseManager.CanCompleteAttackPhase(id))
                        return false;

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
    }
}