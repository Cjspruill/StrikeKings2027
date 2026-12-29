using System;

namespace StrikeKings.Core
{
    public sealed class NowOrNeverValidator
    {
        private readonly PhaseManager phaseManager;

        public MatchState Match => phaseManager.Match;

        internal NowOrNeverValidator(PhaseManager phaseManager)
        {
            this.phaseManager = phaseManager
                ?? throw new ArgumentNullException(
                    nameof(phaseManager));
        }

        internal NowOrNeverValidationResult ValidateDeclaration(
            int playerId,
            int cardInstanceId)
        {
            NowOrNeverValidationResult Finish(
                NowOrNeverValidationOutcome outcome,
                CardInstance card = null,
                int? availableEnergy = null)
            {
                return new NowOrNeverValidationResult(
                    outcome,
                    playerId,
                    cardInstanceId,
                    Match.TurnNumber,
                    Match.RoundNumber,
                    card,
                    availableEnergy);
            }

            if (!Match.IsActive)
                return Finish(NowOrNeverValidationOutcome.MatchInactive);

            if (Match.IsResolving)
                return Finish(NowOrNeverValidationOutcome.ResolutionInProgress);

            if (Match.CurrentPhase != MatchPhase.Attack ||
                phaseManager.IsCurrentTurnAttackPhaseCompleted)
            {
                return Finish(NowOrNeverValidationOutcome.IncorrectPhase);
            }

            if (!Match.TryGetPlayer(
                    playerId,
                    out PlayerState player))
            {
                return Finish(NowOrNeverValidationOutcome.UnknownPlayer);
            }

            if (Match.ActivePlayerId != playerId)
            {
                return Finish(NowOrNeverValidationOutcome.PlayerNotActiveTurn);
            }

            if (!phaseManager.TurnManager.AreParticipantsAvailable())
            {
                return Finish(NowOrNeverValidationOutcome.ParticipantUnavailable);
            }

            if (!phaseManager.TurnManager.IsCurrentTurnInitialized)
            {
                return Finish(NowOrNeverValidationOutcome.TurnUninitialized);
            }

            if (player.CardOperations.LastResolvedTurnNumber !=
                Match.TurnNumber)
            {
                return Finish(NowOrNeverValidationOutcome.TurnDrawNotResolved);
            }

            if (Match.HasCommittedAttackThisTurn)
            {
                return Finish(NowOrNeverValidationOutcome.AttackAlreadyCommitted);
            }

            if (HasUnresolvedCards(Match.PlayerOne) ||
                HasUnresolvedCards(Match.PlayerTwo))
            {
                return Finish(NowOrNeverValidationOutcome.UnresolvedCards);
            }

            if (!Match.ZoneManager.IsRegistered(cardInstanceId))
            {
                return Finish(NowOrNeverValidationOutcome.UnknownCard);
            }

            CardInstance card =
                Match.ZoneManager.GetCard(cardInstanceId);

            if (card.OwnerId != playerId)
            {
                return Finish(
                    NowOrNeverValidationOutcome.WrongCardOwner,
                    card);
            }

            if (card.CardType != CardType.NowOrNever ||
                !(card.Definition is NowOrNeverCardData))
            {
                return Finish(
                    NowOrNeverValidationOutcome.InvalidCardType,
                    card);
            }

            if (Match.ZoneManager.GetZone(cardInstanceId) !=
                CardZone.Hand)
            {
                return Finish(
                    NowOrNeverValidationOutcome.CardNotInHand,
                    card);
            }

            int availableEnergy =
                player.ResourceResolver.AvailableEnergy;

            if (availableEnergy <
                NowOrNeverValidationResult.MinimumEnergyRequired)
            {
                return Finish(
                    NowOrNeverValidationOutcome.InsufficientEnergy,
                    card,
                    availableEnergy);
            }

            PlayerState opponent =
    Match.GetOpponent(playerId);

            if (ModifierResolver.PreventsNewAttackTargeting(
                opponent.Effects,
                Match.TurnNumber,
                Match.RoundNumber))
            {
                return Finish(
                    NowOrNeverValidationOutcome
                        .TargetProtectedByIntimidate,
                    card,
                    availableEnergy);
            }

            return Finish(
                NowOrNeverValidationOutcome.Valid,
                card,
                availableEnergy);
        }

        private static bool HasUnresolvedCards(PlayerState player)
        {
            return player.GetZoneCount(CardZone.CommittedAttack) > 0 ||
                   player.GetZoneCount(CardZone.Resolving) > 0;
        }
    }
}