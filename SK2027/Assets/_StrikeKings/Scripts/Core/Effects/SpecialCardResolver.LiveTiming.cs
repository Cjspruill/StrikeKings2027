namespace StrikeKings.Core
{
    public sealed partial class SpecialCardResolver
    {
        internal SpecialActivationValidationResult
            ValidateLiveAttackActivation(
                int playerId,
                int cardInstanceId,
                int expectedTurnNumber,
                int expectedRoundNumber,
                SpecialActivationTiming timing,
                AttackChainResolutionSession expectedSession,
                int expectedAttemptIndex,
                AttackAttemptExecution expectedExecution = null,
                AttackResult expectedAttack = null,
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
                    timing,
                    expectedSession?.Chain?.SequenceId,
                    expectedAttemptIndex);
            }

            if (!ValidateLiveTimingContext(
                playerId,
                timing,
                expectedSession,
                expectedAttemptIndex,
                expectedExecution,
                expectedAttack))
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .InvalidActivationContext);
            }

            PlayerState owner =
                Match.GetPlayer(playerId);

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

            if (!SupportsLiveTiming(
                    common.Definition.SpecialType,
                    choice,
                    timing,
                    expectedExecution))
            {
                return Finish(
                    SpecialActivationValidationOutcome
                        .InvalidActivationTiming);
            }

            return Finish(
                SpecialActivationValidationOutcome
                    .EligibleForPrerequisiteValidation);
        }

        private bool ValidateLiveTimingContext(
            int playerId,
            SpecialActivationTiming timing,
            AttackChainResolutionSession session,
            int expectedAttemptIndex,
            AttackAttemptExecution expectedExecution,
            AttackResult expectedAttack)
        {
            if (!effects.IsCurrentSpecialTimingSession(
                    session) ||
                !session.Chain.HasPendingAttempt ||
                session.Chain.ResolvedAttemptCount !=
                    expectedAttemptIndex)
            {
                return false;
            }

            if (timing ==
                SpecialActivationTiming.BeforeOwnAttackAttempt)
            {
                return ValidateBeforeOwnAttemptContext(
                    playerId,
                    session,
                    expectedExecution,
                    expectedAttack);
            }

            if (playerId != session.Chain.DefenderId ||
                !effects.IsCurrentSpecialTimingExecution(
                    session,
                    expectedExecution))
            {
                return false;
            }

            switch (timing)
            {
                case SpecialActivationTiming
                    .IncomingAttackBeforeDamage:

                    return session.State ==
                               AttackChainResolutionState
                                   .AwaitingContact &&
                           expectedAttack == null &&
                           !expectedExecution.CompletionClaimed &&
                           expectedExecution.Accuracy != null &&
                           expectedExecution.Accuracy.IsSuccessful;

                case SpecialActivationTiming
                    .AfterIncomingAttackDamage:

                    return ValidateAfterIncomingDamageContext(
                        session,
                        expectedExecution,
                        expectedAttack);

                default:

                    return false;
            }
        }

        private bool ValidateBeforeOwnAttemptContext(
            int playerId,
            AttackChainResolutionSession session,
            AttackAttemptExecution expectedExecution,
            AttackResult expectedAttack)
        {
            if (playerId != session.Chain.AttackerId ||
                session.State !=
                    AttackChainResolutionState.Ready ||
                session.CurrentExecution != null ||
                session.CurrentAttackResult != null ||
                expectedExecution != null ||
                expectedAttack != null ||
                session.Chain.CurrentSelection == null)
            {
                return false;
            }

            int nextCardId =
                session.Chain.CurrentSelection
                    .CardInstanceId;

            if (!Match.ZoneManager.TryGetZone(
                    nextCardId,
                    out CardZone zone) ||
                zone != CardZone.CommittedAttack)
            {
                return false;
            }

            CardInstance card =
                Match.ZoneManager.GetCard(nextCardId);

            return card.OwnerId == playerId &&
                   card.CardType == CardType.Attack;
        }

        private static bool ValidateAfterIncomingDamageContext(
            AttackChainResolutionSession session,
            AttackAttemptExecution execution,
            AttackResult attack)
        {
            return session.State ==
                       AttackChainResolutionState
                           .AwaitingFinalization &&
                   execution.CompletionClaimed &&
                   attack != null &&
                   session.CurrentResolution.HasValue &&
                   session.CurrentResolution.Value.Success &&
                   ReferenceEquals(
                       session.CurrentResolution.Value.Result,
                       attack) &&
                   ReferenceEquals(
                       session.CurrentAttackResult,
                       attack) &&
                   ReferenceEquals(
                       attack.Context,
                       execution.Context) &&
                   attack.IsContact &&
                   !attack.DefenderDefeated;
        }

        private static bool SupportsLiveTiming(
            SpecialType special,
            FightOrFlightChoice choice,
            SpecialActivationTiming timing,
            AttackAttemptExecution execution)
        {
            switch (timing)
            {
                case SpecialActivationTiming
                    .BeforeOwnAttackAttempt:

                    return special switch
                    {
                        SpecialType.FightOrFlight =>
                            choice == FightOrFlightChoice.Fight,

                        SpecialType.Flow => true,
                        SpecialType.Calculate => true,
                        SpecialType.BurnOut => true,
                        SpecialType.AdrenalineRush => true,
                        SpecialType.SecondWind => true,

                        _ => false
                    };

                case SpecialActivationTiming
                    .IncomingAttackBeforeDamage:

                    return special switch
                    {
                        SpecialType.Evade => true,
                        SpecialType.Block => true,
                        SpecialType.PerfectBlock => true,
                        SpecialType.SideStep => true,

                        SpecialType.BiteDown =>
                            execution.Context.ChainId.HasValue,

                        SpecialType.AdrenalineRush => true,
                        SpecialType.SecondWind => true,

                        _ => false
                    };

                case SpecialActivationTiming
                    .AfterIncomingAttackDamage:

                    return special ==
                               SpecialType.AdrenalineRush ||
                           special ==
                               SpecialType.SecondWind;

                default:

                    return false;
            }
        }
    }
}