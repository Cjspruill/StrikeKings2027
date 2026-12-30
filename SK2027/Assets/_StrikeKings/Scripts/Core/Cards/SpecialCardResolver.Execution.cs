namespace StrikeKings.Core
{
    public sealed partial class SpecialCardResolver
    {
        private bool isExecutingSpecial;

        public bool IsExecutingSpecial =>
            isExecutingSpecial;

        internal SpecialCardExecutionResult
            TryExecuteCommittedSpecial(
                SpecialCardCommitment commitment,
                EffectData definition)
        {
            if (!Match.TryAuthorizeSpecialReactionOperation(
                    this, SpecialReactionAuthorityOperation.Execute))
            {
                return new SpecialCardExecutionResult(
                    SpecialCardExecutionOutcome
                        .ReactionAuthorityRequired,
                    commitment);
            }

            if (isCommittingSpecial ||
                isExecutingSpecial ||
                effects.IsResolvingResourceEffect ||
                effects.IsResolvingCardEffect ||
                Match.ZoneManager.IsPublishingChanges ||
                Match.PlayerOne.ResourceResolver
                    .IsResolvingTransaction ||
                Match.PlayerTwo.ResourceResolver
                    .IsResolvingTransaction)
            {
                return new SpecialCardExecutionResult(
                    SpecialCardExecutionOutcome
                        .ExecutionInProgress,
                    commitment);
            }

            if (commitment == null ||
                !OwnsCurrentCommitment(commitment))
            {
                return new SpecialCardExecutionResult(
                    SpecialCardExecutionOutcome
                        .InvalidCommitment,
                    commitment);
            }

            if (commitment.State !=
                SpecialCardCommitmentState.Committed)
            {
                return new SpecialCardExecutionResult(
                    SpecialCardExecutionOutcome
                        .InvalidState,
                    commitment);
            }

            if (!MatchesCommittedEffect(
                commitment, definition))
            {
                return new SpecialCardExecutionResult(
                    SpecialCardExecutionOutcome
                        .InvalidDefinition,
                    commitment);
            }

            if (!HasValidCommittedSpecialCard(commitment))
            {
                return new SpecialCardExecutionResult(
                    SpecialCardExecutionOutcome
                        .InvalidCardZone,
                    commitment);
            }

            if (!HasValidCommittedSpecialContext(
                commitment))
            {
                return new SpecialCardExecutionResult(
                    SpecialCardExecutionOutcome
                        .InvalidActivationContext,
                    commitment);
            }

            if (!commitment.TryClaimEffectExecution())
            {
                return new SpecialCardExecutionResult(
                    SpecialCardExecutionOutcome
                        .InvalidState,
                    commitment);
            }

            isExecutingSpecial = true;

            try
            {
                pendingAuthorizedEffectDefinition = definition;

                EffectResolutionResult resolution =
                    Match.GetPlayer(commitment.PlayerId).Effects
                        .WithGameplaySourceCard(
                            commitment.Card,
                            () => ResolveCommittedSpecialEffect(commitment, definition));

                commitment.RecordEffectResolution(
                    resolution);

                SpecialCardExecutionOutcome outcome;

                if (resolution.Success)
                {
                    outcome =
                        SpecialCardExecutionOutcome.Resolved;
                }
                else if (resolution.HasCommittedActivation)
                {
                    outcome =
                        SpecialCardExecutionOutcome
                            .EffectInterrupted;
                }
                else
                {
                    outcome =
                        SpecialCardExecutionOutcome
                            .EffectRejected;
                }

                return new SpecialCardExecutionResult(
                    outcome,
                    commitment,
                    resolution);
            }
            catch
            {
                commitment.MarkEffectExecutionFailed();

                throw;
            }
            finally
            {
                pendingAuthorizedEffectDefinition = null;
                isExecutingSpecial = false;
            }
        }

        private static bool MatchesCommittedEffect(
            SpecialCardCommitment commitment,
            EffectData definition)
        {
            return definition != null &&
                   definition.IsValidDefinition &&
                   definition.Group ==
                       EffectGroup.Special &&
                   definition.Special ==
                       commitment.Special &&
                   definition.Choice ==
                       commitment.Choice;
        }

        private bool HasValidCommittedSpecialCard(
            SpecialCardCommitment commitment)
        {
            CardInstance card = commitment.Card;

            if (card == null ||
                card.OwnerId != commitment.PlayerId ||
                card.CardType != CardType.Special ||
                !(card.Definition is SpecialCardData data) ||
                data.SpecialType != commitment.Special)
            {
                return false;
            }

            if (!Match.ZoneManager.TryGetZone(
                card.InstanceId,
                out CardZone zone))
            {
                return false;
            }

            return zone == CardZone.Resolving &&
                   ReferenceEquals(
                       Match.ZoneManager.GetCard(
                           card.InstanceId),
                       card);
        }

        private bool HasValidCommittedSpecialContext(
            SpecialCardCommitment commitment)
        {
            if (!Match.IsActive ||
                !Match.IsResolving ||
                Match.TurnNumber != commitment.TurnNumber ||
                Match.RoundNumber != commitment.RoundNumber ||
                !Match.TryGetPlayer(
                    commitment.PlayerId,
                    out PlayerState owner) ||
                owner.IsDisposed ||
                !owner.IsActive ||
                owner.Effects.IsDisposed)
            {
                return false;
            }

            if (commitment.OwnsMatchResolution)
            {
                return HasValidOpenSpecialExecutionContext(
                    commitment);
            }

            return HasValidLiveSpecialExecutionContext(
                commitment);
        }

        private bool HasValidOpenSpecialExecutionContext(
            SpecialCardCommitment commitment)
        {
            if (commitment.Session != null ||
                commitment.Execution != null ||
                commitment.Attack != null)
            {
                return false;
            }

            switch (commitment.Timing)
            {
                case SpecialActivationTiming.OwnTurnOpenPhase:

                    if (Match.ActivePlayerId !=
                        commitment.PlayerId)
                    {
                        return false;
                    }

                    switch (Match.CurrentPhase)
                    {
                        case MatchPhase.BeginDraw:
                        case MatchPhase.EnergyPlacement:
                        case MatchPhase.Cleanup:

                            return true;

                        case MatchPhase.Attack:

                            return
                                !Match.HasCommittedAttackThisTurn;

                        default:

                            return false;
                    }

                case SpecialActivationTiming
                    .OpponentBeforeCommitment:

                    return Match.ActivePlayerId !=
                               commitment.PlayerId &&
                           Match.CurrentPhase ==
                               MatchPhase.Attack &&
                           !Match.HasCommittedAttackThisTurn;

                default:

                    return false;
            }
        }

        private bool HasValidLiveSpecialExecutionContext(
            SpecialCardCommitment commitment)
        {
            AttackChainResolutionSession session =
                commitment.Session;

            AttackAttemptExecution execution =
                commitment.Execution;

            if (session == null ||
                !effects.IsCurrentSpecialTimingSession(
                    session) ||
                !commitment.Validation.AttemptIndex.HasValue ||
                session.Chain.ResolvedAttemptCount !=
                    commitment.Validation.AttemptIndex.Value)
            {
                return false;
            }

            switch (commitment.Timing)
            {
                case SpecialActivationTiming
                    .BeforeOwnAttackAttempt:

                    return commitment.PlayerId ==
                               session.Chain.AttackerId &&
                           session.State ==
                               AttackChainResolutionState.Ready &&
                           session.Chain.HasPendingAttempt &&
                           session.CurrentExecution == null &&
                           session.CurrentAttackResult == null &&
                           execution == null &&
                           commitment.Attack == null;

                case SpecialActivationTiming
                    .IncomingAttackBeforeDamage:

                    return commitment.PlayerId ==
                               session.Chain.DefenderId &&
                           session.State ==
                               AttackChainResolutionState
                                   .AwaitingContact &&
                           execution != null &&
                           ReferenceEquals(
                               session.CurrentExecution,
                               execution) &&
                           effects.IsCurrentSpecialTimingExecution(
                               session,
                               execution) &&
                           !execution.CompletionClaimed &&
                           execution.Accuracy != null &&
                           execution.Accuracy.IsSuccessful &&
                           commitment.Attack == null;

                case SpecialActivationTiming
                    .AfterIncomingAttackDamage:

                    return commitment.PlayerId ==
                               session.Chain.DefenderId &&
                           session.State ==
                               AttackChainResolutionState
                                   .AwaitingFinalization &&
                           execution != null &&
                           ReferenceEquals(
                               session.CurrentExecution,
                               execution) &&
                           effects.IsCurrentSpecialTimingExecution(
                               session,
                               execution) &&
                           commitment.Attack != null &&
                           ReferenceEquals(
                               session.CurrentAttackResult,
                               commitment.Attack) &&
                           commitment.Attack.IsContact &&
                           !commitment.Attack.DefenderDefeated;

                default:

                    return false;
            }
        }

        private EffectResolutionResult
            ResolveCommittedSpecialEffect(
                SpecialCardCommitment commitment,
                EffectData definition)
        {
            int ownerId = commitment.PlayerId;

            int turnNumber = commitment.TurnNumber;

            int roundNumber = commitment.RoundNumber;

            switch (commitment.Special)
            {
                case SpecialType.Evade:
                case SpecialType.Block:
                case SpecialType.PerfectBlock:
                case SpecialType.SideStep:

                    return effects.TryResolveDefenseEffect(
                        ownerId,
                        definition,
                        commitment.Session,
                        commitment.Execution);

                case SpecialType.AdrenalineRush:
                case SpecialType.SecondWind:

                    return effects.TryResolveResourceEffect(
                        ownerId,
                        ownerId,
                        definition,
                        turnNumber,
                        roundNumber);

                case SpecialType.DigDeep:

                    return effects.TryResolveDrawEffect(
                        ownerId,
                        ownerId,
                        definition,
                        turnNumber,
                        roundNumber);

                case SpecialType.FightOrFlight
                    when commitment.Choice ==
                        FightOrFlightChoice.Flight:

                    return effects.TryResolveFlightEffect(
                        ownerId,
                        ownerId,
                        definition,
                        turnNumber,
                        roundNumber);

                case SpecialType.BiteDown:
                case SpecialType.DeepBreath:
                case SpecialType.Intimidate:
                case SpecialType.FightOrFlight:
                case SpecialType.Flow:
                case SpecialType.Calculate:
                case SpecialType.BurnOut:

                    return effects.TryResolvePersistentEffect(
                        ownerId,
                        ownerId,
                        definition,
                        turnNumber,
                        roundNumber);

                default:

                    return new EffectResolutionResult(
                        EffectResolutionOutcome
                            .InvalidDefinition);
            }
        }
    }
}
