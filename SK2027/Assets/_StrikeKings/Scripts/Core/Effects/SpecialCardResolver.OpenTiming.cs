namespace StrikeKings.Core
{
    public sealed partial class SpecialCardResolver
    {
        internal SpecialActivationValidationResult
            ValidateOpenPhaseActivation(
                int playerId,
                int cardInstanceId,
                int expectedTurnNumber,
                int expectedRoundNumber,
                SpecialActivationTiming timing,
                FightOrFlightChoice choice =
                    FightOrFlightChoice.None)
        {
            SpecialActivationValidationResult common =
                ValidateCommonActivation(
                    playerId,
                    cardInstanceId,
                    expectedTurnNumber,
                    expectedRoundNumber,
                    choice);

            if (!common.IsEligibleForTimingValidation)
            {
                return common;
            }

            SpecialActivationValidationResult Finish(
                SpecialActivationValidationOutcome outcome)
            {
                return new SpecialActivationValidationResult(
                    outcome,
                    common.PlayerId,
                    common.CardInstanceId,
                    common.TurnNumber,
                    common.RoundNumber,
                    common.Choice,
                    common.Card,
                    common.RemainingAllowance,
                    timing);
            }

            if (Match.IsResolving ||
                Match.ActivePlayer == null)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .InvalidActivationContext);
            }

            PlayerState owner =
                Match.GetPlayer(playerId);

            bool validContext = timing switch
            {
                SpecialActivationTiming.OwnTurnOpenPhase =>
                    ValidateOwnTurnOpenContext(owner),

                SpecialActivationTiming
                    .OpponentBeforeCommitment =>
                    ValidateOpponentPreCommitmentContext(owner),

                _ => false
            };

            if (!validContext)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .InvalidActivationContext);
            }

            var turnModifiers =
                ModifierResolver.EvaluateTurnModifiers(
                    owner.Effects,
                    Match.ActivePlayer.PlayerId,
                    Match.TurnNumber,
                    Match.RoundNumber);

            if (turnModifiers.RegularSpecialsPrevented)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .SpecialsPrevented);
            }

            bool validTiming = timing switch
            {
                SpecialActivationTiming.OwnTurnOpenPhase =>
                    SupportsOwnTurnOpenTiming(
                        common.Definition.SpecialType,
                        Match.CurrentPhase),

                SpecialActivationTiming
                    .OpponentBeforeCommitment =>
                    SupportsOpponentPreCommitmentTiming(
                        common.Definition.SpecialType),

                _ => false
            };

            if (!validTiming)
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .InvalidActivationTiming);
            }

            return Finish(
                SpecialActivationValidationOutcome
                    .EligibleForPrerequisiteValidation);
        }

        private bool ValidateOwnTurnOpenContext(
            PlayerState owner)
        {
            if (Match.ActivePlayerId != owner.PlayerId)
            {
                return false;
            }

            switch (Match.CurrentPhase)
            {
                case MatchPhase.BeginDraw:
                case MatchPhase.EnergyPlacement:

                    return true;

                case MatchPhase.Attack:

                    return !Match.HasCommittedAttackThisTurn;

                case MatchPhase.Cleanup:

                    return owner.CardOperations
                               .LastResolvedMandatoryCleanupTurn <
                           Match.TurnNumber;

                default:

                    return false;
            }
        }

        private bool ValidateOpponentPreCommitmentContext(
            PlayerState owner)
        {
            return Match.ActivePlayerId != owner.PlayerId &&
                   Match.CurrentPhase == MatchPhase.Attack &&
                   !Match.HasCommittedAttackThisTurn;
        }

        private static bool SupportsOwnTurnOpenTiming(
            SpecialType special,
            MatchPhase phase)
        {
            switch (special)
            {
                case SpecialType.DeepBreath:

                    return phase == MatchPhase.BeginDraw ||
                           phase == MatchPhase.EnergyPlacement;

                case SpecialType.Flow:
                case SpecialType.BurnOut:

                    return phase == MatchPhase.Attack;

                case SpecialType.BiteDown:
                case SpecialType.DigDeep:
                case SpecialType.Intimidate:
                case SpecialType.FightOrFlight:
                case SpecialType.Calculate:
                case SpecialType.AdrenalineRush:
                case SpecialType.SecondWind:

                    return true;

                default:

                    return false;
            }
        }

        private static bool SupportsOpponentPreCommitmentTiming(
            SpecialType special)
        {
            return special switch
            {
                SpecialType.BiteDown => true,
                SpecialType.Intimidate => true,
                SpecialType.AdrenalineRush => true,
                SpecialType.SecondWind => true,

                _ => false
            };
        }
    }
}