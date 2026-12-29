using System;

namespace StrikeKings.Core
{
    public sealed partial class AttackValidator
    {
        private readonly PhaseManager phaseManager;

        public MatchState Match => phaseManager.Match;

        public AttackValidator(PhaseManager phaseManager)
        {
            this.phaseManager = phaseManager ??
                throw new ArgumentNullException(
                    nameof(phaseManager));
        }

        public AttackValidationResult ValidateDeclarationContext(
            int attackerId,
            int defenderId)
        {
            AttackValidationResult Finish(
                AttackValidationOutcome outcome)
            {
                return new AttackValidationResult(
                    outcome,
                    attackerId,
                    defenderId,
                    Match.TurnNumber,
                    Match.RoundNumber);
            }

            if (!Match.IsActive)
            {
                return Finish(
                    AttackValidationOutcome.MatchInactive);
            }

            if (Match.IsResolving)
            {
                return Finish(
                    AttackValidationOutcome.ResolutionInProgress);
            }

            if (Match.CurrentPhase != MatchPhase.Attack)
            {
                return Finish(
                    AttackValidationOutcome.IncorrectPhase);
            }

            if (!Match.TryGetPlayer(
                attackerId,
                out PlayerState attacker))
            {
                return Finish(
                    AttackValidationOutcome.UnknownAttacker);
            }

            if (!Match.TryGetPlayer(
                defenderId,
                out PlayerState defender))
            {
                return Finish(
                    AttackValidationOutcome.UnknownDefender);
            }

            if (attackerId == defenderId)
            {
                return Finish(
                    AttackValidationOutcome.SelfTarget);
            }

            if (!phaseManager.TurnManager.IsPlayerTurn(attackerId))
            {
                return Finish(
                    AttackValidationOutcome.AttackerNotActivePlayer);
            }

            if (!phaseManager.TurnManager.AreParticipantsAvailable())
            {
                return Finish(
                    AttackValidationOutcome.ParticipantUnavailable);
            }

            if (!phaseManager.TurnManager.IsCurrentTurnInitialized)
            {
                return Finish(
                    AttackValidationOutcome.TurnUninitialized);
            }

            if (Match.HasCommittedAttackThisTurn)
            {
                return Finish(
                    AttackValidationOutcome.AttackAlreadyCommitted);
            }

            if (HasUnresolvedCards(attacker) ||
                HasUnresolvedCards(defender))
            {
                return Finish(
                    AttackValidationOutcome.UnresolvedAttackCards);
            }

            if (ModifierResolver.PreventsNewAttackTargeting(
    defender.Effects,
    Match.TurnNumber,
    Match.RoundNumber))
            {
                return Finish(
                    AttackValidationOutcome.TargetProtectedByIntimidate);
            }

            return Finish(AttackValidationOutcome.Valid);
        }

        private static bool HasUnresolvedCards(PlayerState player)
        {
            return player.GetZoneCount(
                    CardZone.CommittedAttack) > 0 ||
                player.GetZoneCount(
                    CardZone.Resolving) > 0;
        }
    }
}