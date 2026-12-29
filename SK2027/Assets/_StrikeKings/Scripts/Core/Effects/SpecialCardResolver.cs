using System;

namespace StrikeKings.Core
{
    public sealed partial class SpecialCardResolver
    {
        private readonly EffectResolver effects;

        internal SpecialAllowanceTracker Allowances
        {
            get;
        }

        public MatchState Match =>
            effects.Match;

        internal SpecialCardResolver(
            EffectResolver effects)
        {
            this.effects = effects ??
                throw new ArgumentNullException(
                    nameof(effects));

            Allowances =
                new SpecialAllowanceTracker(
                    effects.Match);
        }

        internal SpecialActivationValidationResult
            ValidateCommonActivation(
                int playerId,
                int cardInstanceId,
                int expectedTurnNumber,
                int expectedRoundNumber,
                FightOrFlightChoice choice =
                    FightOrFlightChoice.None)
        {
            SpecialActivationValidationResult Finish(
                SpecialActivationValidationOutcome outcome,
                CardInstance card = null,
                int? remainingAllowance = null)
            {
                return new SpecialActivationValidationResult(
                    outcome,
                    playerId,
                    cardInstanceId,
                    Match.TurnNumber,
                    Match.RoundNumber,
                    choice,
                    card,
                    remainingAllowance);
            }

            if (!Match.IsActive)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .MatchInactive);
            }

            if (expectedTurnNumber != Match.TurnNumber ||
                expectedRoundNumber != Match.RoundNumber)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .StaleContext);
            }

            if (!Match.TryGetPlayer(playerId, out _))
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .UnknownPlayer);
            }

            if (!IsParticipantAvailable(Match.PlayerOne) ||
                !IsParticipantAvailable(Match.PlayerTwo))
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .ParticipantUnavailable);
            }

            if (!Match.ZoneManager.TryGetZone(
                    cardInstanceId,
                    out CardZone zone))
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .UnknownCard);
            }

            CardInstance card =
                Match.ZoneManager.GetCard(
                    cardInstanceId);

            if (card.OwnerId != playerId)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .WrongCardOwner,
                    card);
            }

            if (card.CardType != CardType.Special ||
                !(card.Definition is SpecialCardData definition))
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .InvalidCardType,
                    card);
            }

            if (zone != CardZone.Hand)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .CardNotInHand,
                    card);
            }

            if (!IsSupportedSpecial(
                definition.SpecialType))
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .UnsupportedSpecial,
                    card);
            }

            if (!IsValidChoice(
                definition.SpecialType,
                choice))
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .InvalidChoice,
                    card);
            }

            if (definition.EnergyCost != 0)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .UnsupportedEnergyCost,
                    card);
            }

            if (!Allowances.TryGetAllowance(
                playerId,
                out int allowance,
                out int committedUses))
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .ParticipantUnavailable,
                    card);
            }

            int remainingAllowance =
                allowance - committedUses;

            if (remainingAllowance <= 0)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .AllowanceExhausted,
                    card,
                    0);
            }

            return Finish(
                SpecialActivationValidationOutcome
                    .EligibleForTimingValidation,
                card,
                remainingAllowance);
        }

        private static bool IsSupportedSpecial(
            SpecialType special)
        {
            return special switch
            {
                SpecialType.BiteDown => true,
                SpecialType.Evade => true,
                SpecialType.Block => true,
                SpecialType.DigDeep => true,
                SpecialType.DeepBreath => true,
                SpecialType.PerfectBlock => true,
                SpecialType.Intimidate => true,
                SpecialType.FightOrFlight => true,
                SpecialType.SideStep => true,
                SpecialType.Flow => true,
                SpecialType.Calculate => true,
                SpecialType.AdrenalineRush => true,
                SpecialType.BurnOut => true,
                SpecialType.SecondWind => true,

                _ => false
            };
        }

        private static bool IsValidChoice(
            SpecialType special,
            FightOrFlightChoice choice)
        {
            if (special == SpecialType.FightOrFlight)
            {
                return choice == FightOrFlightChoice.Fight ||
                       choice == FightOrFlightChoice.Flight;
            }

            return choice == FightOrFlightChoice.None;
        }

        private static bool IsParticipantAvailable(
            PlayerState player)
        {
            return player != null &&
                   !player.IsDisposed &&
                   player.IsActive &&
                   !player.Cards.IsDisposed &&
                   !player.Cards.Deck.IsDisposed &&
                   !player.Effects.IsDisposed;
        }
    }
}