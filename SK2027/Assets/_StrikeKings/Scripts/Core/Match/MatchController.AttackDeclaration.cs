namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private bool HasAttackDeclarationPhaseContext(
            int attackerId)
        {
            if (!PhaseManager.CanProcessOwnTurnPhase(
                    attackerId,
                    MatchPhase.Attack))
            {
                return false;
            }

            if (PhaseManager.IsCurrentTurnAttackPhaseCompleted)
                return false;

            return Match.ActivePlayer != null &&
                   Match.ActivePlayer.CardOperations
                       .LastResolvedTurnNumber ==
                            Match.TurnNumber;
        }

        internal bool CanDeclareAttackSequence(
            int attackerId,
            int defenderId,
            AttackSequenceSelection sequence,
            int effectCostModifier = 0,
            bool burnOutActive = false,
            bool stunnedActive = false)
        {
            if (GetGameplayCommandBlockReason().HasValue)
                return false;

            if (!HasAttackDeclarationPhaseContext(attackerId))
                return false;

            if (Attacks.HasActiveSequence ||
                Attacks.IsDeclaringSequence ||
                Attacks.IsExecutingAttemptOperation)
            {
                return false;
            }

            ApplyLiveAttackCostAndLinkModifiers(
                attackerId,
                ref effectCostModifier,
                ref burnOutActive,
                ref stunnedActive);

            return Attacks.ValidateDeclaration(
                attackerId,
                defenderId,
                sequence,
                effectCostModifier,
                burnOutActive,
                stunnedActive).IsValid;
        }

        internal AttackDeclarationCommandResult
            DeclareAttackSequence(
                int attackerId,
                int defenderId,
                AttackSequenceSelection sequence,
                int effectCostModifier = 0,
                bool burnOutActive = false,
                bool stunnedActive = false)
        {
            MatchPhase phaseBefore =
                Match.CurrentPhase;

            int turnNumber = Match.TurnNumber;

            AttackDeclarationCommandResult Finish(
                MatchCommandOutcome outcome,
                AttackDeclarationResult? declaration = null)
            {
                return new AttackDeclarationCommandResult(
                    attackerId,
                    defenderId,
                    outcome,
                    phaseBefore,
                    Match.CurrentPhase,
                    turnNumber,
                    declaration);
            }

            MatchCommandOutcome? blockReason =
                GetAuthorizedGameplayCommandBlockReason(
                    ReactionDispatchAction.DeclareAttack);

            if (blockReason.HasValue)
                return Finish(blockReason.Value);

            if (!HasAttackDeclarationPhaseContext(attackerId))
            {
                return Finish(
                    MatchCommandOutcome.PhaseRejected);
            }

            isExecutingCommand = true;

            try
            {
                ApplyLiveAttackCostAndLinkModifiers(
                    attackerId,
                    ref effectCostModifier,
                    ref burnOutActive,
                    ref stunnedActive);

                AttackDeclarationResult declaration =
                    Attacks.TryDeclareSequence(
                        attackerId,
                        defenderId,
                        sequence,
                        effectCostModifier,
                        burnOutActive,
                        stunnedActive);

                return Finish(
                    declaration.Success
                        ? MatchCommandOutcome.Completed
                        : MatchCommandOutcome.PhaseRejected,
                    declaration);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }
    }
}
